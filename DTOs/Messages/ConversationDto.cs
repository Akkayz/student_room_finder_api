namespace student_room_finder_api.DTOs.Messages;

public class ConversationDto
{
  public Guid Id { get; set; }
  public Guid ListingId { get; set; }
  public string ListingTitle { get; set; } = string.Empty;
  public string? ListingImageUrl { get; set; }
  public Guid LandlordId { get; set; }
  public string LandlordName { get; set; } = string.Empty;
  public string? LandlordAvatar { get; set; }
  public Guid TenantId { get; set; }
  public string TenantName { get; set; } = string.Empty;
  public string? TenantAvatar { get; set; }
  public string? LastMessageContent { get; set; }
  public DateTime? LastMessageAt { get; set; }
  public int UnreadCount { get; set; }
  public DateTime CreatedAt { get; set; }
}

public class GetConversationsResponse
{
  public List<ConversationDto> Conversations { get; set; } = new();
  public int TotalCount { get; set; }
}

public class CreateConversationRequest
{
  public Guid ListingId { get; set; }
}

public class CreateConversationResponse
{
  public Guid ConversationId { get; set; }
  public string Message { get; set; } = string.Empty;
}

