namespace student_room_finder_api.DTOs.Admin;

public class ResolveReportRequest
{
    public string Action { get; set; } = string.Empty; // "warning", "hide_listing", "ban_chat"
    public string? AdminNotes { get; set; }
}

public class ViolationDto
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string ViolationType { get; set; } = string.Empty;
    public Guid? ReportId { get; set; }
    public string ActionTaken { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public class UserViolationHistoryDto
{
    public Guid UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public int TotalViolations { get; set; }
    public int ActiveViolations { get; set; }
    public int ListingViolations { get; set; }
    public int ChatViolations { get; set; }
    public DateTime? ChatBanUntil { get; set; }
    public DateTime? PostBanUntil { get; set; }
    public List<ViolationItemDto> RecentViolations { get; set; } = new();
}

public class ViolationItemDto
{
    public Guid Id { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string ActionTaken { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
}

public class ReportDto
{
    public Guid Id { get; set; }
    public string Type { get; set; } = string.Empty; // "listing" or "chat"
    public Guid ReporterId { get; set; }
    public string ReporterName { get; set; } = string.Empty;
    public Guid? ReportedUserId { get; set; }
    public string? ReportedUserName { get; set; }
    public string ReasonType { get; set; } = string.Empty;
    public string? ReasonText { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? AdminNotes { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    
    // For listing reports
    public Guid? ListingId { get; set; }
    public string? ListingTitle { get; set; }
    
    // For chat reports
    public Guid? ConversationId { get; set; }
}
