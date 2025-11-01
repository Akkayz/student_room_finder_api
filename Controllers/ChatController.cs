using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Data;
using student_room_finder_api.DTOs;
using student_room_finder_api.Models;
using student_room_finder_api.Hubs;
using System.Security.Claims;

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

        public ChatController(
            ApplicationDbContext context, 
            ILogger<ChatController> logger,
            IHubContext<ChatHub> chatHubContext)
        {
            _context = context;
            _logger = logger;
            _chatHubContext = chatHubContext;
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

                // Check if conversation already exists
                var existingConversation = await _context.Conversations
                    .Include(c => c.Listing)
                    .Include(c => c.Landlord)
                        .ThenInclude(u => u.Profile)
                    .Include(c => c.Tenant)
                        .ThenInclude(u => u.Profile)
                    .FirstOrDefaultAsync(c => 
                        c.ListingId == request.ListingId && 
                        c.LandlordId == landlordId && 
                        c.TenantId == tenantId);

                if (existingConversation != null)
                {
                    return Ok(MapToConversationDto(existingConversation, currentUserId));
                }

                // Create new conversation
                var conversation = new Conversation
                {
                    ListingId = request.ListingId,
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

                return Ok(MapToConversationDto(conversation, currentUserId));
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
                    var dto = MapToConversationDto(conv, currentUserId);
                    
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

                return Ok(new GetMessagesResponse
                {
                    Messages = messageDtos,
                    Conversation = MapToConversationDto(conversation, currentUserId)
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

                var messageDto = new MessageDto
                {
                    Id = message.Id,
                    ConversationId = message.ConversationId,
                    SenderId = message.SenderId,
                    SenderName = message.Sender?.FullName ?? "Unknown",
                    SenderAvatar = message.Sender?.Profile?.AvatarUrl,
                    Content = message.Content,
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
        /// Block user in conversation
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

            if (conversation.LandlordId == currentUserId)
            {
                conversation.IsBlockedByLandlord = request.IsBlocked;
            }
            else if (conversation.TenantId == currentUserId)
            {
                conversation.IsBlockedByTenant = request.IsBlocked;
            }
            else
            {
                return Forbid();
            }

            await _context.SaveChangesAsync();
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

        private ConversationDto MapToConversationDto(Conversation conversation, Guid currentUserId)
        {
            var isLandlord = conversation.LandlordId == currentUserId;
            var otherUser = isLandlord ? conversation.Tenant : conversation.Landlord;

            return new ConversationDto
            {
                Id = conversation.Id,
                ListingId = conversation.ListingId,
                ListingTitle = conversation.Listing?.Title ?? "Unknown",
                ListingThumbnail = conversation.Listing?.ImageUrls?.FirstOrDefault(),
                LandlordId = conversation.LandlordId,
                TenantId = conversation.TenantId,
                OtherUserId = isLandlord ? conversation.TenantId : conversation.LandlordId,
                OtherUserName = otherUser?.FullName ?? "Unknown",
                OtherUserAvatar = otherUser?.Profile?.AvatarUrl,
                CreatedAt = conversation.CreatedAt,
                // Privacy and moderation status for current user
                IsHidden = isLandlord ? conversation.IsHiddenByLandlord : conversation.IsHiddenByTenant,
                IsSpam = isLandlord ? conversation.IsSpamByLandlord : conversation.IsSpamByTenant,
                IsBlocked = isLandlord ? conversation.IsBlockedByLandlord : conversation.IsBlockedByTenant
            };
        }
    }
}

