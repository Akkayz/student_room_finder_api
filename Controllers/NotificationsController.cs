using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Data;
using student_room_finder_api.DTOs.Notifications;
using student_room_finder_api.Models;
using System.Security.Claims;

namespace student_room_finder_api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class NotificationsController : ControllerBase
{
  private readonly ApplicationDbContext _context;

  public NotificationsController(ApplicationDbContext context)
  {
    _context = context;
  }

  private Guid GetCurrentUserId()
  {
    var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    return Guid.TryParse(userIdClaim, out var userId) ? userId : Guid.Empty;
  }

  /// <summary>
  /// Lấy danh sách thông báo của user hiện tại
  /// </summary>
  [HttpGet]
  public async Task<ActionResult<GetNotificationsResponse>> GetNotifications(
    [FromQuery] int page = 1,
    [FromQuery] int pageSize = 20,
    [FromQuery] bool? isRead = null)
  {
    var userId = GetCurrentUserId();
    if (userId == Guid.Empty)
    {
      return Unauthorized(new { message = "User not authenticated" });
    }

    var query = _context.Notifications
      .Where(n => n.UserId == userId);

    if (isRead.HasValue)
    {
      query = query.Where(n => n.IsRead == isRead.Value);
    }

    var totalCount = await query.CountAsync();
    var unreadCount = await _context.Notifications
      .Where(n => n.UserId == userId && !n.IsRead)
      .CountAsync();

    var notifications = await query
      .OrderByDescending(n => n.CreatedAt)
      .Skip((page - 1) * pageSize)
      .Take(pageSize)
      .Select(n => new NotificationDto
      {
        Id = n.Id,
        Type = n.Type,
        Title = n.Title,
        Message = n.Message,
        RelatedType = n.RelatedType,
        RelatedId = n.RelatedId,
        ActionUrl = n.ActionUrl,
        IsRead = n.IsRead,
        CreatedAt = n.CreatedAt
      })
      .ToListAsync();

    return Ok(new GetNotificationsResponse
    {
      Notifications = notifications,
      TotalCount = totalCount,
      UnreadCount = unreadCount
    });
  }

  /// <summary>
  /// Đánh dấu thông báo đã đọc
  /// </summary>
  [HttpPut("mark-as-read")]
  public async Task<IActionResult> MarkAsRead([FromBody] MarkAsReadRequest request)
  {
    var userId = GetCurrentUserId();
    if (userId == Guid.Empty)
    {
      return Unauthorized(new { message = "User not authenticated" });
    }

    var notifications = await _context.Notifications
      .Where(n => request.NotificationIds.Contains(n.Id) && n.UserId == userId)
      .ToListAsync();

    foreach (var notification in notifications)
    {
      notification.IsRead = true;
    }

    await _context.SaveChangesAsync();

    return Ok(new { message = $"Marked {notifications.Count} notifications as read" });
  }

  /// <summary>
  /// Đánh dấu TẤT CẢ thông báo đã đọc
  /// </summary>
  [HttpPut("mark-all-as-read")]
  public async Task<IActionResult> MarkAllAsRead()
  {
    var userId = GetCurrentUserId();
    if (userId == Guid.Empty)
    {
      return Unauthorized(new { message = "User not authenticated" });
    }

    var count = await _context.Notifications
      .Where(n => n.UserId == userId && !n.IsRead)
      .ExecuteUpdateAsync(n => n.SetProperty(p => p.IsRead, true));

    return Ok(new { message = $"Marked {count} notifications as read" });
  }

  /// <summary>
  /// Xóa thông báo
  /// </summary>
  [HttpDelete("{id}")]
  public async Task<IActionResult> DeleteNotification(Guid id)
  {
    var userId = GetCurrentUserId();
    if (userId == Guid.Empty)
    {
      return Unauthorized(new { message = "User not authenticated" });
    }

    var notification = await _context.Notifications
      .FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId);

    if (notification == null)
    {
      return NotFound(new { message = "Notification not found" });
    }

    _context.Notifications.Remove(notification);
    await _context.SaveChangesAsync();

    return Ok(new { message = "Notification deleted successfully" });
  }

  /// <summary>
  /// Lấy số lượng thông báo chưa đọc
  /// </summary>
  [HttpGet("unread-count")]
  public async Task<ActionResult<int>> GetUnreadCount()
  {
    var userId = GetCurrentUserId();
    if (userId == Guid.Empty)
    {
      return Unauthorized(new { message = "User not authenticated" });
    }

    var count = await _context.Notifications
      .Where(n => n.UserId == userId && !n.IsRead)
      .CountAsync();

    return Ok(new { count });
  }
}

