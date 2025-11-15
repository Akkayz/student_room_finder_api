namespace student_room_finder_api.DTOs.Admin;

public class UserReportDto
{
    public Guid Id { get; set; }
    public Guid ReporterId { get; set; }
    public string ReporterName { get; set; } = string.Empty;
    public string? ReporterAvatar { get; set; }
    public Guid ReportedUserId { get; set; }
    public string ReportedUserName { get; set; } = string.Empty;
    public string? ReportedUserAvatar { get; set; }
    public Guid? ConversationId { get; set; }
    public string? ConversationTitle { get; set; }
    public string ReportType { get; set; } = "user"; // "user" or "listing"
    public string ReasonType { get; set; } = string.Empty;
    public string? ReasonText { get; set; }
    // Images removed for listing reports; keep user report images if needed in future
    public string Status { get; set; } = string.Empty;
    public string? AdminNotes { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}

public class GetReportsResponse
{
    public List<UserReportDto> Reports { get; set; } = new();
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
    public int TotalPages { get; set; }
}

public class UpdateReportStatusRequest
{
    public string Status { get; set; } = string.Empty; // "pending", "reviewed", "resolved", "rejected"
    public string? AdminNotes { get; set; }
}


