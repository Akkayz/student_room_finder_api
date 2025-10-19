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

