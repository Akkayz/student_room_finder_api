namespace student_room_finder_api.DTOs;

public class StartAiChatSessionRequest
{
    public string? InitialMessage { get; set; }
}

public class StartAiChatSessionResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public Guid? SessionId { get; set; }
    public string? AssistantResponse { get; set; }
}

public class SendAiMessageRequest
{
    public Guid SessionId { get; set; }
    public string Message { get; set; } = string.Empty;
}

public class SendAiMessageResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? AssistantResponse { get; set; }
    public List<ListingCardDto>? SuggestedListings { get; set; }
}

public class AiChatSessionDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public bool IsActive { get; set; }
    public List<AiChatMessageDto> Messages { get; set; } = new List<AiChatMessageDto>();
}

public class AiChatMessageDto
{
    public Guid Id { get; set; }
    public string Role { get; set; } = string.Empty; // "user" or "assistant"
    public string Content { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public class GetAiChatHistoryResponse
{
    public bool Success { get; set; }
    public List<AiChatSessionDto> Sessions { get; set; } = new List<AiChatSessionDto>();
}

public class ListingCardDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public double RentPrice { get; set; }
    public double Area { get; set; }
    public string City { get; set; } = string.Empty;
    public string Ward { get; set; } = string.Empty;
    public string? Category { get; set; }
    public string? ImageUrl { get; set; }
}
