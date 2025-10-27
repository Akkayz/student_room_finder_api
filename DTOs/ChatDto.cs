namespace student_room_finder_api.DTOs;

public class ConversationDto
{
    public Guid Id { get; set; }
    public Guid ListingId { get; set; }
    public string ListingTitle { get; set; } = string.Empty;
    public string? ListingThumbnail { get; set; }
    public Guid LandlordId { get; set; }
    public Guid TenantId { get; set; }
    public Guid OtherUserId { get; set; } // ID của người còn lại (không phải current user)
    public string OtherUserName { get; set; } = string.Empty;
    public string? OtherUserAvatar { get; set; }
    public string? LastMessage { get; set; }
    public DateTime? LastMessageAt { get; set; }
    public int UnreadCount { get; set; }
    public DateTime CreatedAt { get; set; }
}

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
    public bool IsMine { get; set; } // Is current user the sender
}

public class StartConversationRequest
{
    public Guid ListingId { get; set; }
}

public class SendMessageRequest
{
    public Guid ConversationId { get; set; }
    public string Content { get; set; } = string.Empty;
}

public class GetConversationsResponse
{
    public List<ConversationDto> Conversations { get; set; } = new();
    public int TotalUnread { get; set; }
}

public class GetMessagesResponse
{
    public List<MessageDto> Messages { get; set; } = new();
    public ConversationDto Conversation { get; set; } = null!;
}

public class SendMessageResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public MessageDto? MessageData { get; set; }
}

