namespace student_room_finder_api.DTOs;

/// <summary>
/// DTO hiển thị thông tin gói VIP
/// </summary>
public class VipPackageDto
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
}

/// <summary>
/// DTO hiển thị subscription của user
/// </summary>
public class UserSubscriptionDto
{
  public Guid Id { get; set; }
  public Guid PackageId { get; set; }
  public string PackageName { get; set; } = string.Empty;
  public string Badge { get; set; } = string.Empty;
  public DateTime StartDate { get; set; }
  public DateTime EndDate { get; set; }
  public string Status { get; set; } = string.Empty;
  public int DaysRemaining { get; set; }
  public int? MaxListings { get; set; }
  public int PriorityLevel { get; set; }
  public bool SkipReview { get; set; }
}

/// <summary>
/// Request mua gói VIP
/// </summary>
public class PurchaseVipRequest
{
  public Guid PackageId { get; set; }
}

/// <summary>
/// Response sau khi mua gói VIP
/// </summary>
public class PurchaseVipResponse
{
  public bool Success { get; set; }
  public string Message { get; set; } = string.Empty;
  public UserSubscriptionDto? Subscription { get; set; }
  public decimal NewBalance { get; set; }
}
