namespace student_room_finder_api.Models;

public class AiChatSession
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public User? User { get; set; }
    public string Title { get; set; } = "Cuộc trò chuyện mới";
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public bool IsActive { get; set; } = true;
    
    // Navigation
    public ICollection<AiChatMessage> Messages { get; set; } = new List<AiChatMessage>();
}
