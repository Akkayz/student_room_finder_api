using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Data;
using student_room_finder_api.DTOs;
using student_room_finder_api.Models;
using student_room_finder_api.Hubs;
using student_room_finder_api.Services;
using System.Security.Claims;
using System.Text.Json;

namespace student_room_finder_api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize] // All chat endpoints require authentication
    public class ChatController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<ChatController> _logger;
        private readonly IHubContext<ChatHub> _chatHubContext;
        private readonly ICloudinaryService? _cloudinaryService;

        public ChatController(
            ApplicationDbContext context, 
            ILogger<ChatController> logger,
            IHubContext<ChatHub> chatHubContext,
            ICloudinaryService? cloudinaryService = null)
        {
            _context = context;
            _logger = logger;
            _chatHubContext = chatHubContext;
            _cloudinaryService = cloudinaryService;
        }

        /// <summary>
        /// Start or get existing conversation with listing owner
        /// </summary>
        [HttpPost("start")]
        public async Task<ActionResult<ConversationDto>> StartConversation([FromBody] StartConversationRequest request)
        {
            try
            {
                var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(userIdClaim, out var currentUserId))
                {
                    return Unauthorized(new { message = "Không thể xác định người dùng" });
                }

                // Get listing
                var listing = await _context.Listings
                    .Include(l => l.User)
                        .ThenInclude(u => u!.Profile)
                    .FirstOrDefaultAsync(l => l.Id == request.ListingId);

                if (listing == null)
                {
                    return NotFound(new { message = "Không tìm thấy bài đăng" });
                }

                if (!listing.UserId.HasValue)
                {
                    return BadRequest(new { message = "Bài đăng không có chủ sở hữu" });
                }

                // Can't chat with yourself
                if (listing.UserId.Value == currentUserId)
                {
                    return BadRequest(new { message = "Không thể chat với chính mình" });
                }

                var landlordId = listing.UserId.Value;
                var tenantId = currentUserId;

                // Find existing conversation between these two users (regardless of listing)
                // Only one conversation should exist between two users
                var existingConversation = await _context.Conversations
                    .Include(c => c.Listing)
                    .Include(c => c.Landlord)
                        .ThenInclude(u => u.Profile)
                    .Include(c => c.Tenant)
                        .ThenInclude(u => u.Profile)
                    .FirstOrDefaultAsync(c => 
                        ((c.LandlordId == landlordId && c.TenantId == tenantId) ||
                         (c.LandlordId == tenantId && c.TenantId == landlordId)));

                if (existingConversation != null)
                {
                    // Update ListingId to the latest listing if different (for reference)
                    // This allows the conversation to show the most recent listing preview
                    if (existingConversation.ListingId != request.ListingId)
                    {
                        existingConversation.ListingId = request.ListingId;
                        await _context.SaveChangesAsync();
                        // Reload listing
                        await _context.Entry(existingConversation).Reference(c => c.Listing).LoadAsync();
                    }
                    
                    var dto = await MapToConversationDtoAsync(existingConversation, currentUserId);
                    return Ok(dto);
                }

                // Create new conversation (only one conversation between two users)
                var conversation = new Conversation
                {
                    ListingId = request.ListingId, // Initial listing, but conversation can reference other listings via messages
                    LandlordId = landlordId,
                    TenantId = tenantId,
                    CreatedAt = DateTime.UtcNow
                };

                _context.Conversations.Add(conversation);
                await _context.SaveChangesAsync();

                // Load navigation properties
                await _context.Entry(conversation).Reference(c => c.Listing).LoadAsync();
                await _context.Entry(conversation).Reference(c => c.Landlord).LoadAsync();
                if (conversation.Landlord != null)
                {
                    await _context.Entry(conversation.Landlord).Reference(u => u.Profile).LoadAsync();
                }
                await _context.Entry(conversation).Reference(c => c.Tenant).LoadAsync();
                if (conversation.Tenant != null)
                {
                    await _context.Entry(conversation.Tenant).Reference(u => u.Profile).LoadAsync();
                }

                _logger.LogInformation("Created conversation {ConversationId} between {TenantId} and {LandlordId}", 
                    conversation.Id, tenantId, landlordId);

                var conversationDto = await MapToConversationDtoAsync(conversation, currentUserId);
                return Ok(conversationDto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error starting conversation for listing {ListingId}", request.ListingId);
                return StatusCode(500, new { message = "Lỗi khi tạo cuộc trò chuyện" });
            }
        }

        /// <summary>
        /// Get all conversations for current user
        /// </summary>
        [HttpGet]
        public async Task<ActionResult<GetConversationsResponse>> GetConversations()
        {
            try
            {
                var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(userIdClaim, out var currentUserId))
                {
                    return Unauthorized(new { message = "Không thể xác định người dùng" });
                }

                var conversations = await _context.Conversations
                    .Include(c => c.Listing)
                    .Include(c => c.Landlord)
                        .ThenInclude(u => u.Profile)
                    .Include(c => c.Tenant)
                        .ThenInclude(u => u.Profile)
                    .Where(c => c.LandlordId == currentUserId || c.TenantId == currentUserId)
                    .OrderByDescending(c => c.LastMessageAt ?? c.CreatedAt)
                    .ToListAsync();

                var conversationDtos = new List<ConversationDto>();
                int totalUnread = 0;

                foreach (var conv in conversations)
                {
                    var dto = await MapToConversationDtoAsync(conv, currentUserId);
                    
                    // Get last message
                    var lastMessage = await _context.Messages
                        .Where(m => m.ConversationId == conv.Id)
                        .OrderByDescending(m => m.CreatedAt)
                        .FirstOrDefaultAsync();

                    if (lastMessage != null)
                    {
                        dto.LastMessage = lastMessage.Content;
                        dto.LastMessageAt = lastMessage.CreatedAt;
                    }

                    // Count unread messages
                    var unreadCount = await _context.Messages
                        .Where(m => m.ConversationId == conv.Id && m.SenderId != currentUserId && !m.IsRead)
                        .CountAsync();

                    dto.UnreadCount = unreadCount;
                    totalUnread += unreadCount;

                    conversationDtos.Add(dto);
                }

                return Ok(new GetConversationsResponse
                {
                    Conversations = conversationDtos,
                    TotalUnread = totalUnread
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting conversations");
                return StatusCode(500, new { message = "Lỗi khi lấy danh sách cuộc trò chuyện" });
            }
        }

        /// <summary>
        /// Get messages in a conversation
        /// </summary>
        [HttpGet("{conversationId}/messages")]
        public async Task<ActionResult<GetMessagesResponse>> GetMessages(Guid conversationId)
        {
            try
            {
                var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(userIdClaim, out var currentUserId))
                {
                    return Unauthorized(new { message = "Không thể xác định người dùng" });
                }

                var conversation = await _context.Conversations
                    .Include(c => c.Listing)
                    .Include(c => c.Landlord)
                        .ThenInclude(u => u.Profile)
                    .Include(c => c.Tenant)
                        .ThenInclude(u => u.Profile)
                    .FirstOrDefaultAsync(c => c.Id == conversationId);

                if (conversation == null)
                {
                    return NotFound(new { message = "Không tìm thấy cuộc trò chuyện" });
                }

                // Check if user is part of this conversation
                if (conversation.LandlordId != currentUserId && conversation.TenantId != currentUserId)
                {
                    return Forbid();
                }

                var messages = await _context.Messages
                    .Include(m => m.Sender)
                        .ThenInclude(u => u!.Profile)
                    .Include(m => m.Listing)
                    .Where(m => m.ConversationId == conversationId)
                    .OrderBy(m => m.CreatedAt)
                    .ToListAsync();

                var messageDtos = messages.Select(m => new MessageDto
                {
                    Id = m.Id,
                    ConversationId = m.ConversationId,
                    SenderId = m.SenderId,
                    SenderName = m.Sender?.FullName ?? "Unknown",
                    SenderAvatar = m.Sender?.Profile?.AvatarUrl,
                    Content = m.Content,
                    ListingId = m.ListingId,
                    ListingTitle = m.Listing?.Title,
                    ListingThumbnail = m.Listing?.ImageUrls?.FirstOrDefault(),
                    IsRead = m.IsRead,
                    CreatedAt = m.CreatedAt,
                    IsMine = m.SenderId == currentUserId
                }).ToList();

                // Mark messages as read
                var unreadMessages = messages.Where(m => m.SenderId != currentUserId && !m.IsRead).ToList();
                if (unreadMessages.Any())
                {
                    foreach (var msg in unreadMessages)
                    {
                        msg.IsRead = true;
                    }
                    await _context.SaveChangesAsync();
                }

                var conversationDto = await MapToConversationDtoAsync(conversation, currentUserId);
                return Ok(new GetMessagesResponse
                {
                    Messages = messageDtos,
                    Conversation = conversationDto
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting messages for conversation {ConversationId}", conversationId);
                return StatusCode(500, new { message = "Lỗi khi lấy tin nhắn" });
            }
        }

        /// <summary>
        /// Send a message
        /// </summary>
        [HttpPost("send")]
        public async Task<ActionResult<SendMessageResponse>> SendMessage([FromBody] SendMessageRequest request)
        {
            try
            {
                var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(userIdClaim, out var currentUserId))
                {
                    return Unauthorized(new SendMessageResponse 
                    { 
                        Success = false, 
                        Message = "Không thể xác định người dùng" 
                    });
                }

                // Check if user is banned from chatting
                var user = await _context.Users.FindAsync(currentUserId);
                if (user?.ChatBanUntil.HasValue == true && user.ChatBanUntil.Value > DateTime.UtcNow)
                {
                    var banTimeRemaining = user.ChatBanUntil.Value - DateTime.UtcNow;
                    var hours = (int)Math.Ceiling(banTimeRemaining.TotalHours);
                    return StatusCode(403, new SendMessageResponse 
                    { 
                        Success = false, 
                        Message = $"Bạn đã bị khóa chức năng nhắn tin. Thời gian còn lại: {hours} giờ."
                    });
                }

                if (string.IsNullOrWhiteSpace(request.Content))
                {
                    return BadRequest(new SendMessageResponse 
                    { 
                        Success = false, 
                        Message = "Nội dung tin nhắn không được để trống" 
                    });
                }

                var conversation = await _context.Conversations
                    .Include(c => c.Listing)
                    .FirstOrDefaultAsync(c => c.Id == request.ConversationId);

                if (conversation == null)
                {
                    return NotFound(new SendMessageResponse 
                    { 
                        Success = false, 
                        Message = "Không tìm thấy cuộc trò chuyện" 
                    });
                }

                // Check if user is part of this conversation
                if (conversation.LandlordId != currentUserId && conversation.TenantId != currentUserId)
                {
                    return Forbid();
                }

                // Check if user is blocked (bi-directional check)
                bool isBlocked = false;
                string blockedMessage = string.Empty;
                
                if (conversation.LandlordId == currentUserId)
                {
                    // Current user is landlord
                    if (conversation.IsBlockedByLandlord)
                    {
                        // Current user (landlord) blocked the tenant
                        isBlocked = true;
                        blockedMessage = "Bạn đã chặn người dùng này. Bỏ chặn để có thể gửi tin nhắn.";
                    }
                    else if (conversation.IsBlockedByTenant)
                    {
                        // Tenant blocked the current user (landlord)
                        isBlocked = true;
                        blockedMessage = "Bạn đã bị người dùng này chặn. Không thể gửi tin nhắn.";
                    }
                }
                else if (conversation.TenantId == currentUserId)
                {
                    // Current user is tenant
                    if (conversation.IsBlockedByTenant)
                    {
                        // Current user (tenant) blocked the landlord
                        isBlocked = true;
                        blockedMessage = "Bạn đã chặn người dùng này. Bỏ chặn để có thể gửi tin nhắn.";
                    }
                    else if (conversation.IsBlockedByLandlord)
                    {
                        // Landlord blocked the current user (tenant)
                        isBlocked = true;
                        blockedMessage = "Bạn đã bị người dùng này chặn. Không thể gửi tin nhắn.";
                    }
                }

                if (isBlocked)
                {
                    return BadRequest(new SendMessageResponse 
                    { 
                        Success = false, 
                        Message = blockedMessage 
                    });
                }

                // Create message
                var message = new Message
                {
                    ConversationId = request.ConversationId,
                    SenderId = currentUserId,
                    Content = request.Content.Trim(),
                    ListingId = request.ListingId, // Optional: link to listing being discussed
                    IsRead = false,
                    CreatedAt = DateTime.UtcNow
                };

                _context.Messages.Add(message);

                // Update conversation last message time
                conversation.LastMessageAt = DateTime.UtcNow;

                await _context.SaveChangesAsync();

                // Load sender info
                await _context.Entry(message).Reference(m => m.Sender).LoadAsync();
                if (message.Sender != null)
                {
                    await _context.Entry(message.Sender).Reference(u => u.Profile).LoadAsync();
                }

                // Send notification to other user
                var recipientId = conversation.LandlordId == currentUserId 
                    ? conversation.TenantId 
                    : conversation.LandlordId;

                var notification = new Notification
                {
                    UserId = recipientId,
                    Type = "new_message",
                    Title = "Tin nhắn mới",
                    Message = $"{message.Sender?.FullName ?? "Ai đó"} đã gửi tin nhắn cho bạn về bài đăng '{conversation.Listing?.Title ?? "Unknown"}'",
                    RelatedType = "conversation",
                    RelatedId = conversation.Id,
                    ActionUrl = $"/chat/{conversation.Id}",
                    IsRead = false,
                    CreatedAt = DateTime.UtcNow
                };
                _context.Notifications.Add(notification);
                await _context.SaveChangesAsync();

                // Load listing if ListingId is provided
                if (message.ListingId.HasValue)
                {
                    await _context.Entry(message).Reference(m => m.Listing).LoadAsync();
                }

                var messageDto = new MessageDto
                {
                    Id = message.Id,
                    ConversationId = message.ConversationId,
                    SenderId = message.SenderId,
                    SenderName = message.Sender?.FullName ?? "Unknown",
                    SenderAvatar = message.Sender?.Profile?.AvatarUrl,
                    Content = message.Content,
                    ListingId = message.ListingId,
                    ListingTitle = message.Listing?.Title,
                    ListingThumbnail = message.Listing?.ImageUrls?.FirstOrDefault(),
                    IsRead = message.IsRead,
                    CreatedAt = message.CreatedAt,
                    IsMine = true
                };

                // Broadcast message via SignalR to all clients in the conversation group
                await _chatHubContext.Clients
                    .Group($"conversation_{conversation.Id}")
                    .SendAsync("ReceiveMessage", messageDto);

                _logger.LogInformation("Broadcasted message {MessageId} to conversation {ConversationId} via SignalR", 
                    message.Id, conversation.Id);

                return Ok(new SendMessageResponse
                {
                    Success = true,
                    Message = "Gửi tin nhắn thành công",
                    MessageData = messageDto
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error sending message");
                return StatusCode(500, new SendMessageResponse 
                { 
                    Success = false, 
                    Message = "Lỗi khi gửi tin nhắn" 
                });
            }
        }

        /// <summary>
        /// Hide conversation for current user
        /// </summary>
        [HttpPut("{conversationId}/hide")]
        public async Task<IActionResult> HideConversation(Guid conversationId, [FromBody] HideConversationRequest request)
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdClaim, out var currentUserId))
            {
                return Unauthorized();
            }

            var conversation = await _context.Conversations.FindAsync(conversationId);
            if (conversation == null)
            {
                return NotFound();
            }

            if (conversation.LandlordId == currentUserId)
            {
                conversation.IsHiddenByLandlord = request.IsHidden;
            }
            else if (conversation.TenantId == currentUserId)
            {
                conversation.IsHiddenByTenant = request.IsHidden;
            }
            else
            {
                return Forbid();
            }

            await _context.SaveChangesAsync();
            return Ok(new { success = true, message = request.IsHidden ? "Đã ẩn hội thoại" : "Đã bỏ ẩn hội thoại" });
        }

        /// <summary>
        /// Mark conversation as spam
        /// </summary>
        [HttpPut("{conversationId}/spam")]
        public async Task<IActionResult> MarkAsSpam(Guid conversationId, [FromBody] MarkSpamRequest request)
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdClaim, out var currentUserId))
            {
                return Unauthorized();
            }

            var conversation = await _context.Conversations.FindAsync(conversationId);
            if (conversation == null)
            {
                return NotFound();
            }

            if (conversation.LandlordId == currentUserId)
            {
                conversation.IsSpamByLandlord = request.IsSpam;
            }
            else if (conversation.TenantId == currentUserId)
            {
                conversation.IsSpamByTenant = request.IsSpam;
            }
            else
            {
                return Forbid();
            }

            await _context.SaveChangesAsync();
            return Ok(new { success = true, message = request.IsSpam ? "Đã đánh dấu là rác" : "Đã bỏ đánh dấu rác" });
        }

        /// <summary>
        /// Block user in conversation - applies to ALL conversations between the two users
        /// </summary>
        [HttpPut("{conversationId}/block")]
        public async Task<IActionResult> BlockUser(Guid conversationId, [FromBody] BlockUserRequest request)
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdClaim, out var currentUserId))
            {
                return Unauthorized();
            }

            var conversation = await _context.Conversations.FindAsync(conversationId);
            if (conversation == null)
            {
                return NotFound();
            }

            // Determine the other user ID
            Guid otherUserId;
            if (conversation.LandlordId == currentUserId)
            {
                otherUserId = conversation.TenantId;
            }
            else if (conversation.TenantId == currentUserId)
            {
                otherUserId = conversation.LandlordId;
            }
            else
            {
                return Forbid();
            }

            // Find ALL conversations between these two users
            var allConversations = await _context.Conversations
                .Where(c => 
                    (c.LandlordId == currentUserId && c.TenantId == otherUserId) ||
                    (c.LandlordId == otherUserId && c.TenantId == currentUserId))
                .ToListAsync();

            // Apply blocking state to all conversations between these two users
            foreach (var conv in allConversations)
            {
                if (conv.LandlordId == currentUserId)
                {
                    conv.IsBlockedByLandlord = request.IsBlocked;
                }
                else if (conv.TenantId == currentUserId)
                {
                    conv.IsBlockedByTenant = request.IsBlocked;
                }
            }

            await _context.SaveChangesAsync();
            
            _logger.LogInformation("User {UserId} {Action} user {OtherUserId} in {Count} conversations", 
                currentUserId, request.IsBlocked ? "blocked" : "unblocked", otherUserId, allConversations.Count);
            
            return Ok(new { success = true, message = request.IsBlocked ? "Đã chặn người dùng" : "Đã bỏ chặn người dùng" });
        }

        /// <summary>
        /// Get media (images/videos) from conversation
        /// </summary>
        [HttpGet("{conversationId}/media")]
        public async Task<ActionResult<List<ConversationMediaDto>>> GetConversationMedia(Guid conversationId)
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdClaim, out var currentUserId))
            {
                return Unauthorized();
            }

            var conversation = await _context.Conversations
                .Include(c => c.Messages)
                .FirstOrDefaultAsync(c => c.Id == conversationId);

            if (conversation == null)
            {
                return NotFound();
            }

            if (conversation.LandlordId != currentUserId && conversation.TenantId != currentUserId)
            {
                return Forbid();
            }

            // For now, return empty list since we don't have media in messages yet
            // This can be extended later when we add support for sending images/videos
            var media = new List<ConversationMediaDto>();
            
            return Ok(media);
        }

        private async Task<ConversationDto> MapToConversationDtoAsync(Conversation conversation, Guid currentUserId)
        {
            var isLandlord = conversation.LandlordId == currentUserId;
            var otherUser = isLandlord ? conversation.Tenant : conversation.Landlord;
            var otherUserId = isLandlord ? conversation.TenantId : conversation.LandlordId;

            // Check blocking status across ALL conversations between these two users
            // This ensures consistent blocking state across multiple conversations
            bool isBlockedByMe = false;
            bool isBlockedByOther = false;

            // Find any conversation where current user blocked the other user
            var anyConversationBlockedByMe = await _context.Conversations
                .Where(c =>
                    ((c.LandlordId == currentUserId && c.TenantId == otherUserId) ||
                     (c.LandlordId == otherUserId && c.TenantId == currentUserId)) &&
                    ((c.LandlordId == currentUserId && c.IsBlockedByLandlord) ||
                     (c.TenantId == currentUserId && c.IsBlockedByTenant)))
                .AnyAsync();

            // Find any conversation where other user blocked current user
            var anyConversationBlockedByOther = await _context.Conversations
                .Where(c =>
                    ((c.LandlordId == currentUserId && c.TenantId == otherUserId) ||
                     (c.LandlordId == otherUserId && c.TenantId == currentUserId)) &&
                    ((c.LandlordId == otherUserId && c.IsBlockedByLandlord) ||
                     (c.TenantId == otherUserId && c.IsBlockedByTenant)))
                .AnyAsync();

            isBlockedByMe = anyConversationBlockedByMe;
            isBlockedByOther = anyConversationBlockedByOther;

            // Check if current user is banned from chatting
            var currentUser = await _context.Users.FindAsync(currentUserId);
            var isChatBanned = currentUser?.ChatBanUntil.HasValue == true && currentUser.ChatBanUntil.Value > DateTime.UtcNow;

            return new ConversationDto
            {
                Id = conversation.Id,
                ListingId = conversation.ListingId,
                ListingTitle = conversation.Listing?.Title ?? "Unknown",
                ListingThumbnail = conversation.Listing?.ImageUrls?.FirstOrDefault(),
                LandlordId = conversation.LandlordId,
                TenantId = conversation.TenantId,
                OtherUserId = otherUserId,
                OtherUserName = otherUser?.FullName ?? "Unknown",
                OtherUserAvatar = otherUser?.Profile?.AvatarUrl,
                CreatedAt = conversation.CreatedAt,
                // Privacy and moderation status for current user
                IsHidden = isLandlord ? conversation.IsHiddenByLandlord : conversation.IsHiddenByTenant,
                IsSpam = isLandlord ? conversation.IsSpamByLandlord : conversation.IsSpamByTenant,
                IsBlocked = isBlockedByMe || isBlockedByOther, // Blocked if either party blocked in ANY conversation
                IsBlockedByMe = isBlockedByMe, // Whether current user blocked in ANY conversation
                IsChatBanned = isChatBanned // Whether current user is banned from chatting by admin
            };
        }

        /// <summary>
        /// Report a user in conversation
        /// </summary>
        [HttpPost("{conversationId}/report-user")]
        public async Task<ActionResult<ReportUserResponse>> ReportUser(
            Guid conversationId,
            [FromForm] string reasonType,
            [FromForm] string? reasonText,
            [FromForm] IFormFileCollection? images)
        {
            try
            {
                _logger.LogInformation("ReportUser called for conversation {ConversationId}, reasonType: '{ReasonType}', reasonText length: {ReasonTextLength}, images count: {ImagesCount}", 
                    conversationId, reasonType ?? "NULL", reasonText?.Length ?? 0, images?.Count ?? 0);

                var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(userIdClaim, out var currentUserId))
                {
                    return Unauthorized(new ReportUserResponse 
                    { 
                        Success = false, 
                        Message = "Không thể xác định người dùng" 
                    });
                }

                // Validate reason type
                if (string.IsNullOrWhiteSpace(reasonType))
                {
                    _logger.LogWarning("ReportUser: reasonType is null or empty. Request form keys: {Keys}", 
                        string.Join(", ", Request.Form.Keys));
                    return BadRequest(new ReportUserResponse 
                    { 
                        Success = false, 
                        Message = "Vui lòng chọn lý do báo cáo" 
                    });
                }

                var validReasonTypes = new[] { "harassment", "fraud", "inappropriate", "other" };
                var normalizedReasonType = reasonType.Trim().ToLower();
                
                if (!validReasonTypes.Contains(normalizedReasonType))
                {
                    _logger.LogWarning("ReportUser: Invalid reasonType received: {ReasonType}", reasonType);
                    return BadRequest(new ReportUserResponse 
                    { 
                        Success = false, 
                        Message = $"Lý do báo cáo không hợp lệ: {reasonType}" 
                    });
                }

                // If reason type is "other", reasonText is required
                if (normalizedReasonType == "other" && string.IsNullOrWhiteSpace(reasonText))
                {
                    return BadRequest(new ReportUserResponse 
                    { 
                        Success = false, 
                        Message = "Vui lòng nhập lý do báo cáo" 
                    });
                }

                // Get conversation
                var conversation = await _context.Conversations
                    .Include(c => c.Landlord)
                    .Include(c => c.Tenant)
                    .FirstOrDefaultAsync(c => c.Id == conversationId);

                if (conversation == null)
                {
                    return NotFound(new ReportUserResponse 
                    { 
                        Success = false, 
                        Message = "Không tìm thấy hội thoại" 
                    });
                }

                // Check if current user is part of this conversation
                if (conversation.LandlordId != currentUserId && conversation.TenantId != currentUserId)
                {
                    return Forbid();
                }

                // Determine reported user (the other user in conversation)
                var reportedUserId = conversation.LandlordId == currentUserId 
                    ? conversation.TenantId 
                    : conversation.LandlordId;

                // Create report first to get reportId for organized folder structure
                var report = new UserReport
                {
                    Id = Guid.NewGuid(),
                    ReporterId = currentUserId,
                    ReportedUserId = reportedUserId,
                    ConversationId = conversationId,
                    ReasonType = normalizedReasonType,
                    ReasonText = reasonText?.Trim(),
                    Status = "pending",
                };

                // Upload images if provided (using reportId for organized folder structure)
                // Folder structure: reports/report-{reportId}
                List<string> imageUrls = new List<string>();
                if (images != null && images.Count > 0 && _cloudinaryService != null)
                {
                    foreach (var image in images)
                    {
                        if (image.Length > 0)
                        {
                            // Validate file type
                            var allowedTypes = new[] { "image/jpeg", "image/jpg", "image/png", "image/webp" };
                            if (!allowedTypes.Contains(image.ContentType.ToLower()))
                            {
                                continue; // Skip invalid files
                            }

                            // Validate file size (10MB max)
                            if (image.Length > 10 * 1024 * 1024)
                            {
                                continue; // Skip oversized files
                            }

                            try
                            {
                                using var stream = image.OpenReadStream();
                                // Organized folder: reports/report-{reportId}
                                // This ensures each report has its own folder, making it easy to manage
                                // and delete all images when a report is deleted
                                var folderPath = $"reports/report-{report.Id}";
                                var result = await _cloudinaryService.UploadImageAsync(
                                    stream, 
                                    image.FileName, 
                                    folderPath
                                );
                                imageUrls.Add(result.SecureUrl.ToString());
                                _logger.LogInformation("Report image uploaded to folder: {Folder}, PublicId: {PublicId}", folderPath, result.PublicId);
                            }
                            catch (Exception ex)
                            {
                                _logger.LogError(ex, "Error uploading report image: {FileName}", image.FileName);
                                // Continue with other images
                            }
                        }
                    }
                }

                // Set images to report
                report.Images = imageUrls.Count > 0 ? JsonSerializer.Serialize(imageUrls) : null;
                report.CreatedAt = DateTime.UtcNow;

                _context.UserReports.Add(report);
                await _context.SaveChangesAsync();

                _logger.LogInformation("User {ReporterId} reported user {ReportedUserId} in conversation {ConversationId}", 
                    currentUserId, reportedUserId, conversationId);

                return Ok(new ReportUserResponse
                {
                    Success = true,
                    Message = "Đã gửi báo cáo thành công. Chúng tôi sẽ xem xét trong thời gian sớm nhất.",
                    ReportId = report.Id
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error reporting user in conversation {ConversationId}", conversationId);
                return StatusCode(500, new ReportUserResponse 
                { 
                    Success = false, 
                    Message = "Có lỗi xảy ra khi gửi báo cáo" 
                });
            }
        }
    }
}

