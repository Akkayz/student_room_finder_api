namespace student_room_finder_api.DTOs.Admin;

public class UserListDto
{
  public Guid UserId { get; set; }
  public string? Username { get; set; }
  public string? FullName { get; set; }
  public string? Email { get; set; }
  public string? Phone { get; set; }
  public string? Picture { get; set; }
  public bool IsLocked { get; set; }
  public DateTime? ChatBanUntil { get; set; }
  public DateTime? PostBanUntil { get; set; }
  public DateTime CreatedAt { get; set; }
  public List<string> Roles { get; set; } = new();
  public int TotalListings { get; set; }
}

public class UpdateUserRolesRequest
{
  public Guid UserId { get; set; }
  public List<string> RoleNames { get; set; } = new();
}

public class LockUserRequest
{
  public Guid UserId { get; set; }
  public bool IsLocked { get; set; }
  public string? Reason { get; set; }
}

public class DeleteUserRequest
{
  public Guid UserId { get; set; }
  public string? Reason { get; set; }
}

public class UnbanUserRequest
{
  public Guid UserId { get; set; }
  public string BanType { get; set; } = "both"; // "chat", "post", or "both"
}
