using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Data;
using student_room_finder_api.DTOs.Messages;
using student_room_finder_api.Models;
using System.Security.Claims;

namespace student_room_finder_api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class MessagesController : ControllerBase
{
  private readonly ApplicationDbContext _context;

  public MessagesController(ApplicationDbContext context)
  {
    _context = context;
  }

  private Guid GetCurrentUserId()
  {
    var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    return Guid.TryParse(userIdClaim, out var userId) ? userId : Guid.Empty;
  }

  /// <summary>
  /// Lấy danh sách messages trong một conversation
  /// </summary>
  [HttpGet]
  public async Task<ActionResult<GetMessagesResponse>> GetMessages(
    [FromQuery] Guid conversationId,
    [FromQuery] int page = 1,
    [FromQuery] int pageSize = 50)
  {
    var userId = GetCurrentUserId();
    if (userId == Guid.Empty)
    {
      return Unauthorized(new { message = "User not authenticated" });
    }

    // Kiểm tra user có quyền xem conversation này không
    var conversation = await _context.Conversations
      .Include(c => c.Listing)
      .Include(c => c.Landlord)
      .ThenInclude(l => l!.Profile)
      .Include(c => c.Tenant)
      .ThenInclude(t => t!.Profile)
      .FirstOrDefaultAsync(c => c.Id == conversationId);

    if (conversation == null)
    {
      return NotFound(new { message = "Conversation not found" });
    }

    if (conversation.LandlordId != userId && conversation.TenantId != userId)
    {
      return Forbid();
    }

    // Lấy messages
    var query = _context.Messages
      .Where(m => m.ConversationId == conversationId)
      .Include(m => m.Sender)
      .ThenInclude(s => s!.Profile);

    var totalCount = await query.CountAsync();

    var messages = await query
      .OrderBy(m => m.CreatedAt)
      .Skip((page - 1) * pageSize)
      .Take(pageSize)
      .Select(m => new MessageDto
      {
        Id = m.Id,
        ConversationId = m.ConversationId,
        SenderId = m.SenderId,
        SenderName = m.Sender!.FullName,
        SenderAvatar = m.Sender.Profile != null ? m.Sender.Profile.AvatarUrl : null,
        Content = m.Content,
        IsRead = m.IsRead,
        CreatedAt = m.CreatedAt
      })
      .ToListAsync();

    // Đánh dấu messages từ người khác là đã đọc
    var unreadMessageIds = messages
      .Where(m => m.SenderId != userId && !m.IsRead)
      .Select(m => m.Id)
      .ToList();

    if (unreadMessageIds.Any())
    {
      await _context.Messages
        .Where(m => unreadMessageIds.Contains(m.Id))
        .ExecuteUpdateAsync(m => m.SetProperty(p => p.IsRead, true));
    }

    // Thông tin conversation
    var otherUser = conversation.LandlordId == userId ? conversation.Tenant : conversation.Landlord;

    var conversationInfo = new ConversationInfoDto
    {
      ListingId = conversation.ListingId,
      ListingTitle = conversation.Listing?.Title ?? "",
      ListingImageUrl = conversation.Listing?.ImageUrls?.FirstOrDefault(),
      OtherUserId = otherUser!.Id,
      OtherUserName = otherUser.FullName,
      OtherUserAvatar = otherUser.Profile?.AvatarUrl
    };

    return Ok(new GetMessagesResponse
    {
      Messages = messages,
      TotalCount = totalCount,
      ConversationInfo = conversationInfo
    });
  }

  /// <summary>
  /// Gửi message mới
  /// </summary>
  [HttpPost]
  public async Task<ActionResult<SendMessageResponse>> SendMessage([FromBody] SendMessageRequest request)
  {
    var userId = GetCurrentUserId();
    if (userId == Guid.Empty)
    {
      return Unauthorized(new { message = "User not authenticated" });
    }

    // Check if user is banned from chatting
    var user = await _context.Users.FindAsync(userId);
    if (user?.ChatBanUntil.HasValue == true && user.ChatBanUntil.Value > DateTime.UtcNow)
    {
      var banTimeRemaining = user.ChatBanUntil.Value - DateTime.UtcNow;
      var hours = (int)Math.Ceiling(banTimeRemaining.TotalHours);
      return StatusCode(403, new { 
        success = false, 
        message = $"Bạn đã bị khóa chức năng nhắn tin. Thời gian còn lại: {hours} giờ."
      });
    }

    // Validate content
    if (string.IsNullOrWhiteSpace(request.Content))
    {
      return BadRequest(new { message = "Message content cannot be empty" });
    }

    // Kiểm tra conversation tồn tại và user có quyền
    var conversation = await _context.Conversations
      .Include(c => c.Landlord)
      .Include(c => c.Tenant)
      .FirstOrDefaultAsync(c => c.Id == request.ConversationId);

    if (conversation == null)
    {
      return NotFound(new { message = "Conversation not found" });
    }

    if (conversation.LandlordId != userId && conversation.TenantId != userId)
    {
      return Forbid();
    }

    // Tạo message mới
    var newMessage = new Message
    {
      ConversationId = request.ConversationId,
      SenderId = userId,
      Content = request.Content.Trim(),
      IsRead = false,
      CreatedAt = DateTime.UtcNow
    };

    _context.Messages.Add(newMessage);

    // Update last_message_at của conversation
    conversation.LastMessageAt = DateTime.UtcNow;

    await _context.SaveChangesAsync();

    // Tạo thông báo cho người nhận
    var recipientId = conversation.LandlordId == userId ? conversation.TenantId : conversation.LandlordId;

    var notification = new Notification
    {
      UserId = recipientId,
      Type = "new_message",
      Title = "Tin nhắn mới",
      Message = $"{User.FindFirst(ClaimTypes.Name)?.Value ?? "Someone"} đã gửi tin nhắn cho bạn",
      RelatedType = "conversation",
      RelatedId = conversation.Id,
      ActionUrl = $"/messages/{conversation.Id}",
      IsRead = false,
      CreatedAt = DateTime.UtcNow
    };

    _context.Notifications.Add(notification);
    await _context.SaveChangesAsync();

    // Load thông tin sender để trả về
    var sender = await _context.Users
      .Include(u => u.Profile)
      .FirstOrDefaultAsync(u => u.Id == userId);

    var messageDto = new MessageDto
    {
      Id = newMessage.Id,
      ConversationId = newMessage.ConversationId,
      SenderId = newMessage.SenderId,
      SenderName = sender?.FullName ?? "",
      SenderAvatar = sender?.Profile?.AvatarUrl,
      Content = newMessage.Content,
      IsRead = newMessage.IsRead,
      CreatedAt = newMessage.CreatedAt
    };

    return Ok(new SendMessageResponse
    {
      Message = messageDto,
      Status = "Message sent successfully"
    });
  }
}

