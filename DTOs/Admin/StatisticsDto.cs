namespace student_room_finder_api.DTOs.Admin;

public class DashboardStatisticsDto
{
  public int TotalUsers { get; set; }
  public int NewUsersThisMonth { get; set; }
  public int TotalListings { get; set; }
  public int PendingListings { get; set; }
  public int ApprovedListings { get; set; }
  public int RejectedListings { get; set; }
  public int NewListingsThisMonth { get; set; }
  public int TotalCategories { get; set; }
  public List<CategoryStatDto> CategoryStats { get; set; } = new();
  public List<MonthlyStatDto> MonthlyStats { get; set; } = new();
  public List<TopUserDto> TopPosters { get; set; } = new();
  public List<ActivityTrendDto> ActivityTrends { get; set; } = new();
  public ListingStatusBreakdownDto StatusBreakdown { get; set; } = new();
}

public class CategoryStatDto
{
  public int CategoryId { get; set; }
  public string? CategoryName { get; set; }
  public int ListingCount { get; set; }
  public decimal Percentage { get; set; }
}

public class MonthlyStatDto
{
  public int Year { get; set; }
  public int Month { get; set; }
  public int NewUsers { get; set; }
  public int NewListings { get; set; }
}

public class TopUserDto
{
  public Guid UserId { get; set; }
  public string? FullName { get; set; }
  public string? Email { get; set; }
  public string? Picture { get; set; }
  public int ListingCount { get; set; }
}

public class ActivityTrendDto
{
  public int Year { get; set; }
  public int Month { get; set; }
  public int Comments { get; set; }
  public int Messages { get; set; }
  public int Favorites { get; set; }
}

public class ListingStatusBreakdownDto
{
  public int Draft { get; set; }
  public int Pending { get; set; }
  public int Approved { get; set; }
  public int Rejected { get; set; }
  public int Expired { get; set; }
}

