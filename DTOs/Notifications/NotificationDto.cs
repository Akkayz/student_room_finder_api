namespace student_room_finder_api.DTOs.Notifications;

public class NotificationDto
{
  public Guid Id { get; set; }
  public string Type { get; set; } = string.Empty;
  public string Title { get; set; } = string.Empty;
  public string Message { get; set; } = string.Empty;
  public string? RelatedType { get; set; }
  public Guid? RelatedId { get; set; }
  public string? ActionUrl { get; set; }
  public bool IsRead { get; set; }
  public DateTime CreatedAt { get; set; }
}

public class GetNotificationsResponse
{
  public List<NotificationDto> Notifications { get; set; } = new();
  public int TotalCount { get; set; }
  public int UnreadCount { get; set; }
}

public class MarkAsReadRequest
{
  public List<Guid> NotificationIds { get; set; } = new();
}

public class CreateNotificationRequest
{
  public Guid UserId { get; set; }
  public string Type { get; set; } = string.Empty;
  public string Title { get; set; } = string.Empty;
  public string Message { get; set; } = string.Empty;
  public string? RelatedType { get; set; }
  public Guid? RelatedId { get; set; }
  public string? ActionUrl { get; set; }
}

