namespace student_room_finder_api.Models;

public class AiChatMessage
{
    public Guid Id { get; set; }
    public Guid SessionId { get; set; }
    public AiChatSession? Session { get; set; }
    public string Role { get; set; } = string.Empty; // "user" or "assistant"
    public string Content { get; set; } = string.Empty;
    public string? FunctionCall { get; set; } // JSON string of function calls if any
    public string? FunctionResponse { get; set; } // JSON string of function responses if any
    public DateTime CreatedAt { get; set; }
}
