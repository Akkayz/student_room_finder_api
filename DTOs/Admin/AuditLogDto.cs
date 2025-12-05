namespace student_room_finder_api.DTOs.Admin;

/// <summary>
/// DTO for audit log list item
/// </summary>
public class AuditLogDto
{
  public Guid Id { get; set; }
  public Guid UserId { get; set; }
  public string UserName { get; set; } = string.Empty;
  public string Action { get; set; } = string.Empty;
  public string ActionDisplayName { get; set; } = string.Empty;
  public string EntityType { get; set; } = string.Empty;
  public Guid? EntityId { get; set; }
  public string? OldValues { get; set; }
  public string? NewValues { get; set; }
  public string? IpAddress { get; set; }
  public string? UserAgent { get; set; }
  public DateTime CreatedAt { get; set; }
}

/// <summary>
/// Request for querying audit logs
/// </summary>
public class AuditLogQueryRequest
{
  public int Page { get; set; } = 1;
  public int PageSize { get; set; } = 20;
  public string? UserSearch { get; set; }
  public Guid? UserId { get; set; }
  public string? Action { get; set; }
  public string? EntityType { get; set; }
  public string? IpAddress { get; set; }
  public DateTime? StartDate { get; set; }
  public DateTime? EndDate { get; set; }
}

/// <summary>
/// DTO for available actions in filter dropdown
/// </summary>
public class AuditActionDto
{
  public string Value { get; set; } = string.Empty;
  public string DisplayName { get; set; } = string.Empty;
}

/// <summary>
/// DTO for audit log export request
/// </summary>
public class AuditLogExportRequest
{
  public string? UserSearch { get; set; }
  public Guid? UserId { get; set; }
  public string? Action { get; set; }
  public string? EntityType { get; set; }
  public string? IpAddress { get; set; }
  public DateTime? StartDate { get; set; }
  public DateTime? EndDate { get; set; }
  public int MaxRecords { get; set; } = 5000;
}
