namespace student_room_finder_api.DTOs.Admin;

// ==================== VIP PACKAGE DTOs ====================

public class VipPackageListDto
{
  public Guid Id { get; set; }
  public string Name { get; set; } = string.Empty;
  public string? Description { get; set; }
  public decimal Price { get; set; }
  public int DurationDays { get; set; }
  public int? MaxListings { get; set; }
  public int PriorityLevel { get; set; }
  public bool SkipReview { get; set; }
  public string Badge { get; set; } = string.Empty;
  public bool IsActive { get; set; }
  public DateTime CreatedAt { get; set; }
  public int ActiveSubscriptions { get; set; }
}

public class CreateVipPackageRequest
{
  public string Name { get; set; } = string.Empty;
  public string? Description { get; set; }
  public decimal Price { get; set; }
  public int DurationDays { get; set; } = 30;
  public int? MaxListings { get; set; }
  public int PriorityLevel { get; set; } = 1;
  public bool SkipReview { get; set; } = false;
  public string Badge { get; set; } = string.Empty;
  public bool IsActive { get; set; } = true;
}

public class UpdateVipPackageRequest
{
  public string? Name { get; set; }
  public string? Description { get; set; }
  public decimal? Price { get; set; }
  public int? DurationDays { get; set; }
  public int? MaxListings { get; set; }
  public int? PriorityLevel { get; set; }
  public bool? SkipReview { get; set; }
  public string? Badge { get; set; }
  public bool? IsActive { get; set; }
}

// ==================== VIP SUBSCRIPTION DTOs ====================

public class VipSubscriptionListDto
{
  public Guid Id { get; set; }
  public Guid UserId { get; set; }
  public string? UserFullName { get; set; }
  public string? UserEmail { get; set; }
  public string? UserAvatar { get; set; }
  public Guid PackageId { get; set; }
  public string PackageName { get; set; } = string.Empty;
  public string Badge { get; set; } = string.Empty;
  public DateTime StartDate { get; set; }
  public DateTime EndDate { get; set; }
  public string Status { get; set; } = string.Empty;
  public DateTime CreatedAt { get; set; }
  public int DaysRemaining { get; set; }
}

public class GrantVipRequest
{
  public Guid UserId { get; set; }
  public Guid PackageId { get; set; }
  public string? Reason { get; set; }
  public int? CustomDurationDays { get; set; }
}

public class ExtendVipRequest
{
  public int AdditionalDays { get; set; }
  public string? Reason { get; set; }
}
