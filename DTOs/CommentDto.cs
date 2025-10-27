namespace student_room_finder_api.DTOs;

public class CommentDto
{
    public Guid Id { get; set; }
    public Guid ListingId { get; set; }
    public Guid UserId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string? UserAvatar { get; set; }
    public Guid? ParentCommentId { get; set; }
    public string Content { get; set; } = string.Empty;
    public bool IsDeleted { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<CommentDto> Replies { get; set; } = new List<CommentDto>();
    public bool CanDelete { get; set; } // Current user can delete (removed CanEdit and IsEdited)
}

public class CreateCommentRequest
{
    public Guid ListingId { get; set; }
    public Guid? ParentCommentId { get; set; } // Null for top-level comments
    public string Content { get; set; } = string.Empty;
}

// UpdateCommentRequest removed - edit functionality not allowed

public class CommentResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public CommentDto? Comment { get; set; }
}

public class GetCommentsResponse
{
    public List<CommentDto> Comments { get; set; } = new List<CommentDto>();
    public int TotalCount { get; set; }
}

