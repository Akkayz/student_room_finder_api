namespace student_room_finder_api.DTOs;

public class StartConversationRequest
{
    public Guid ListingId { get; set; }
}

public class ConversationDto
{
    public Guid Id { get; set; }
    public Guid ListingId { get; set; }
    public string ListingTitle { get; set; } = string.Empty;
    public string? ListingThumbnail { get; set; }
    public Guid LandlordId { get; set; }
    public Guid TenantId { get; set; }
    public Guid OtherUserId { get; set; }
    public string OtherUserName { get; set; } = string.Empty;
    public string? OtherUserAvatar { get; set; }
    public string? LastMessage { get; set; }
    public DateTime? LastMessageAt { get; set; }
    public int UnreadCount { get; set; }
    public DateTime CreatedAt { get; set; }

    // Privacy and moderation status for the current user
    public bool IsHidden { get; set; }
    public bool IsSpam { get; set; }
    public bool IsBlocked { get; set; }
    public bool IsBlockedByMe { get; set; } // Whether current user blocked the other user
    public bool IsChatBanned { get; set; } // Whether current user is banned from chatting by admin
}

public class MessageDto
{
    public Guid Id { get; set; }
    public Guid ConversationId { get; set; }
    public Guid SenderId { get; set; }
    public string SenderName { get; set; } = string.Empty;
    public string? SenderAvatar { get; set; }
    public string Content { get; set; } = string.Empty;
    public Guid? ListingId { get; set; } // Optional: listing being discussed
    public string? ListingTitle { get; set; } // Listing title if ListingId is provided
    public string? ListingThumbnail { get; set; } // Listing thumbnail if ListingId is provided
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; }
    public bool IsMine { get; set; } // Indicates if the message was sent by the current user
}

public class GetConversationsResponse
{
    public List<ConversationDto> Conversations { get; set; } = new List<ConversationDto>();
    public int TotalUnread { get; set; }
}

public class GetMessagesResponse
{
    public List<MessageDto> Messages { get; set; } = new List<MessageDto>();
    public ConversationDto? Conversation { get; set; }
}

public class SendMessageRequest
{
    public Guid ConversationId { get; set; }
    public string Content { get; set; } = string.Empty;
    public Guid? ListingId { get; set; } // Optional: listing being discussed in this message
}

public class SendMessageResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public MessageDto? MessageData { get; set; }
}

public class HideConversationRequest
{
    public bool IsHidden { get; set; }
}

public class MarkSpamRequest
{
    public bool IsSpam { get; set; }
}

public class BlockUserRequest
{
    public bool IsBlocked { get; set; }
}

public class ConversationMediaDto
{
    public Guid Id { get; set; }
    public string Type { get; set; } = string.Empty; // "image" or "video"
    public string Url { get; set; } = string.Empty;
    public string? ThumbnailUrl { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class ReportConversationRequest
{
    public string Reason { get; set; } = string.Empty;
    public string? Description { get; set; }
}

public class ReportUserRequest
{
    public string ReasonType { get; set; } = string.Empty; // "harassment", "fraud", "inappropriate", "other"
    public string? ReasonText { get; set; } // Required when ReasonType is "other"
    public List<string>? ImageUrls { get; set; } // URLs of uploaded images
}

public class ReportUserResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public Guid? ReportId { get; set; }
}
