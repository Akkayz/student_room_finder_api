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
public class ConversationsController : ControllerBase
{
  private readonly ApplicationDbContext _context;

  public ConversationsController(ApplicationDbContext context)
  {
    _context = context;
  }

  private Guid GetCurrentUserId()
  {
    var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    return Guid.TryParse(userIdClaim, out var userId) ? userId : Guid.Empty;
  }

  /// <summary>
  /// Lấy danh sách conversations của user hiện tại
  /// </summary>
  [HttpGet]
  public async Task<ActionResult<GetConversationsResponse>> GetConversations(
    [FromQuery] int page = 1,
    [FromQuery] int pageSize = 20)
  {
    var userId = GetCurrentUserId();
    if (userId == Guid.Empty)
    {
      return Unauthorized(new { message = "User not authenticated" });
    }

    var query = _context.Conversations
      .Where(c => c.LandlordId == userId || c.TenantId == userId)
      .Include(c => c.Listing)
      .Include(c => c.Landlord)
      .ThenInclude(l => l!.Profile)
      .Include(c => c.Tenant)
      .ThenInclude(t => t!.Profile)
      .Include(c => c.Messages.OrderByDescending(m => m.CreatedAt).Take(1));

    var totalCount = await query.CountAsync();

    var conversations = await query
      .OrderByDescending(c => c.LastMessageAt)
      .Skip((page - 1) * pageSize)
      .Take(pageSize)
      .ToListAsync();

    var conversationDtos = new List<ConversationDto>();

    foreach (var conv in conversations)
    {
      var lastMessage = conv.Messages.FirstOrDefault();
      var unreadCount = await _context.Messages
        .Where(m => m.ConversationId == conv.Id && m.SenderId != userId && !m.IsRead)
        .CountAsync();

      var otherUser = conv.LandlordId == userId ? conv.Tenant : conv.Landlord;
      var currentUserIsLandlord = conv.LandlordId == userId;

      conversationDtos.Add(new ConversationDto
      {
        Id = conv.Id,
        ListingId = conv.ListingId,
        ListingTitle = conv.Listing?.Title ?? "",
        ListingImageUrl = conv.Listing?.ImageUrls?.FirstOrDefault(),
        LandlordId = conv.LandlordId,
        LandlordName = conv.Landlord?.FullName ?? "",
        LandlordAvatar = conv.Landlord?.Profile?.AvatarUrl,
        TenantId = conv.TenantId,
        TenantName = conv.Tenant?.FullName ?? "",
        TenantAvatar = conv.Tenant?.Profile?.AvatarUrl,
        LastMessageContent = lastMessage?.Content,
        LastMessageAt = lastMessage?.CreatedAt,
        UnreadCount = unreadCount,
        CreatedAt = conv.CreatedAt
      });
    }

    return Ok(new GetConversationsResponse
    {
      Conversations = conversationDtos,
      TotalCount = totalCount
    });
  }

  /// <summary>
  /// Tạo conversation mới (hoặc lấy conversation đã tồn tại)
  /// </summary>
  [HttpPost]
  public async Task<ActionResult<CreateConversationResponse>> CreateConversation(
    [FromBody] CreateConversationRequest request)
  {
    var tenantId = GetCurrentUserId();
    if (tenantId == Guid.Empty)
    {
      return Unauthorized(new { message = "User not authenticated" });
    }

    // Kiểm tra listing có tồn tại không
    var listing = await _context.Listings
      .Include(l => l.User)
      .FirstOrDefaultAsync(l => l.Id == request.ListingId);

    if (listing == null)
    {
      return NotFound(new { message = "Listing not found" });
    }

    var landlordId = listing.UserId!.Value;

    // Không cho phép tự chat với chính mình
    if (landlordId == tenantId)
    {
      return BadRequest(new { message = "You cannot chat with yourself" });
    }

    // Kiểm tra đã có conversation chưa
    var existingConversation = await _context.Conversations
      .FirstOrDefaultAsync(c =>
        c.ListingId == request.ListingId &&
        c.LandlordId == landlordId &&
        c.TenantId == tenantId);

    if (existingConversation != null)
    {
      return Ok(new CreateConversationResponse
      {
        ConversationId = existingConversation.Id,
        Message = "Conversation already exists"
      });
    }

    // Tạo conversation mới
    var newConversation = new Conversation
    {
      ListingId = request.ListingId,
      LandlordId = landlordId,
      TenantId = tenantId,
      CreatedAt = DateTime.UtcNow,
      LastMessageAt = DateTime.UtcNow
    };

    _context.Conversations.Add(newConversation);
    await _context.SaveChangesAsync();

    return Ok(new CreateConversationResponse
    {
      ConversationId = newConversation.Id,
      Message = "Conversation created successfully"
    });
  }

  /// <summary>
  /// Lấy chi tiết conversation (thông tin listing + user)
  /// </summary>
  [HttpGet("{conversationId}")]
  public async Task<ActionResult<ConversationDto>> GetConversation(Guid conversationId)
  {
    var userId = GetCurrentUserId();
    if (userId == Guid.Empty)
    {
      return Unauthorized(new { message = "User not authenticated" });
    }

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

    // Kiểm tra quyền truy cập
    if (conversation.LandlordId != userId && conversation.TenantId != userId)
    {
      return Forbid();
    }

    var unreadCount = await _context.Messages
      .Where(m => m.ConversationId == conversationId && m.SenderId != userId && !m.IsRead)
      .CountAsync();

    return Ok(new ConversationDto
    {
      Id = conversation.Id,
      ListingId = conversation.ListingId,
      ListingTitle = conversation.Listing?.Title ?? "",
      ListingImageUrl = conversation.Listing?.ImageUrls?.FirstOrDefault(),
      LandlordId = conversation.LandlordId,
      LandlordName = conversation.Landlord?.FullName ?? "",
      LandlordAvatar = conversation.Landlord?.Profile?.AvatarUrl,
      TenantId = conversation.TenantId,
      TenantName = conversation.Tenant?.FullName ?? "",
      TenantAvatar = conversation.Tenant?.Profile?.AvatarUrl,
      UnreadCount = unreadCount,
      CreatedAt = conversation.CreatedAt
    });
  }
}

