namespace student_room_finder_api.DTOs.Messages;

public class MessageDto
{
  public Guid Id { get; set; }
  public Guid ConversationId { get; set; }
  public Guid SenderId { get; set; }
  public string SenderName { get; set; } = string.Empty;
  public string? SenderAvatar { get; set; }
  public string Content { get; set; } = string.Empty;
  public bool IsRead { get; set; }
  public DateTime CreatedAt { get; set; }
}

public class GetMessagesResponse
{
  public List<MessageDto> Messages { get; set; } = new();
  public int TotalCount { get; set; }
  public ConversationInfoDto? ConversationInfo { get; set; }
}

public class ConversationInfoDto
{
  public Guid ListingId { get; set; }
  public string ListingTitle { get; set; } = string.Empty;
  public string? ListingImageUrl { get; set; }
  public Guid OtherUserId { get; set; }
  public string OtherUserName { get; set; } = string.Empty;
  public string? OtherUserAvatar { get; set; }
}

public class SendMessageRequest
{
  public Guid ConversationId { get; set; }
  public string Content { get; set; } = string.Empty;
}

public class SendMessageResponse
{
  public MessageDto Message { get; set; } = new();
  public string Status { get; set; } = string.Empty;
}

