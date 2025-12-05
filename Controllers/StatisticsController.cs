using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Authorization;
using student_room_finder_api.Data;
using student_room_finder_api.DTOs.Admin;

namespace student_room_finder_api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = PolicyNames.CanViewStatistics)]
public class StatisticsController : ControllerBase
{
  private readonly ApplicationDbContext _context;
  private readonly ILogger<StatisticsController> _logger;

  public StatisticsController(ApplicationDbContext context, ILogger<StatisticsController> logger)
  {
    _context = context;
    _logger = logger;
  }

  /// <summary>
  /// Get dashboard statistics
  /// </summary>
  [HttpGet("dashboard")]
  public async Task<ActionResult<DashboardStatisticsDto>> GetDashboardStatistics()
  {
    try
    {
      var now = DateTime.UtcNow;
      var firstDayOfMonth = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

      // Total users
      var totalUsers = await _context.Users.CountAsync();

      // New users this month
      var newUsersThisMonth = await _context.Users
        .Where(u => u.CreatedAt >= firstDayOfMonth)
        .CountAsync();

      // Total listings (excluding deleted AND draft - only count submitted listings)
      var totalListings = await _context.Listings
        .Where(l => l.DeletedAt == null && l.Status != "draft")
        .CountAsync();

      // Listings by status (excluding deleted and draft)
      var pendingListings = await _context.Listings
        .Where(l => l.DeletedAt == null && l.Status == "pending")
        .CountAsync();

      var approvedListings = await _context.Listings
        .Where(l => l.DeletedAt == null && l.Status == "published")
        .CountAsync();

      var rejectedListings = await _context.Listings
        .Where(l => l.DeletedAt == null && l.Status == "rejected")
        .CountAsync();

      // New listings this month (excluding deleted and draft)
      var newListingsThisMonth = await _context.Listings
        .Where(l => l.DeletedAt == null && l.Status != "draft" && l.CreatedAt >= firstDayOfMonth)
        .CountAsync();

      // Total categories
      var totalCategories = await _context.Categories.CountAsync();

      // Category statistics (excluding deleted and draft)
      var categoryStats = await _context.Categories
        .Select(c => new CategoryStatDto
        {
          CategoryId = c.Id,
          CategoryName = c.Name,
          ListingCount = _context.Listings.Count(l => l.DeletedAt == null && l.Status != "draft" && l.CategoryId == c.Id),
          Percentage = totalListings > 0
            ? (decimal)_context.Listings.Count(l => l.DeletedAt == null && l.Status != "draft" && l.CategoryId == c.Id) / totalListings * 100
            : 0
        })
        .OrderByDescending(cs => cs.ListingCount)
        .ToListAsync();

      // Monthly statistics (last 6 months)
      var monthlyStats = new List<MonthlyStatDto>();
      for (int i = 5; i >= 0; i--)
      {
        var monthDate = now.AddMonths(-i);
        var monthStart = new DateTime(monthDate.Year, monthDate.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var monthEnd = monthStart.AddMonths(1);

        var newUsers = await _context.Users
          .Where(u => u.CreatedAt >= monthStart && u.CreatedAt < monthEnd)
          .CountAsync();

        var newListings = await _context.Listings
          .Where(l => l.DeletedAt == null && l.Status != "draft" && l.CreatedAt >= monthStart && l.CreatedAt < monthEnd)
          .CountAsync();

        monthlyStats.Add(new MonthlyStatDto
        {
          Year = monthStart.Year,
          Month = monthStart.Month,
          NewUsers = newUsers,
          NewListings = newListings
        });
      }

      // Top posters (excluding deleted and draft listings)
      var topPosters = await _context.Users
        .Include(u => u.Profile)
        .Select(u => new TopUserDto
        {
          UserId = u.Id,
          FullName = u.FullName,
          Email = u.Email,
          Picture = u.Profile != null ? u.Profile.AvatarUrl : null,
          ListingCount = _context.Listings.Count(l => l.DeletedAt == null && l.Status != "draft" && l.UserId == u.Id)
        })
        .Where(u => u.ListingCount > 0)
        .OrderByDescending(u => u.ListingCount)
        .Take(10)
        .ToListAsync();

      // Activity trends (last 6 months)
      var activityTrends = new List<ActivityTrendDto>();
      for (int i = 5; i >= 0; i--)
      {
        var monthDate = now.AddMonths(-i);
        var monthStart = new DateTime(monthDate.Year, monthDate.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var monthEnd = monthStart.AddMonths(1);

        var comments = await _context.Comments
          .Where(c => c.CreatedAt >= monthStart && c.CreatedAt < monthEnd)
          .CountAsync();

        var messages = await _context.Messages
          .Where(m => m.CreatedAt >= monthStart && m.CreatedAt < monthEnd)
          .CountAsync();

        var favorites = await _context.Favorites
          .Where(f => f.CreatedAt >= monthStart && f.CreatedAt < monthEnd)
          .CountAsync();

        activityTrends.Add(new ActivityTrendDto
        {
          Year = monthStart.Year,
          Month = monthStart.Month,
          Comments = comments,
          Messages = messages,
          Favorites = favorites
        });
      }

      // Listing status breakdown (excluding deleted and draft)
      var statusBreakdown = new ListingStatusBreakdownDto
      {
        Draft = 0, // Not counting drafts in statistics
        Pending = await _context.Listings.CountAsync(l => l.DeletedAt == null && l.Status == "pending"),
        Approved = await _context.Listings.CountAsync(l => l.DeletedAt == null && l.Status == "published"),
        Rejected = await _context.Listings.CountAsync(l => l.DeletedAt == null && l.Status == "rejected"),
        Expired = await _context.Listings.CountAsync(l => l.DeletedAt == null && l.Status == "expired")
      };

      var statistics = new DashboardStatisticsDto
      {
        TotalUsers = totalUsers,
        NewUsersThisMonth = newUsersThisMonth,
        TotalListings = totalListings,
        PendingListings = pendingListings,
        ApprovedListings = approvedListings,
        RejectedListings = rejectedListings,
        NewListingsThisMonth = newListingsThisMonth,
        TotalCategories = totalCategories,
        CategoryStats = categoryStats,
        MonthlyStats = monthlyStats,
        TopPosters = topPosters,
        ActivityTrends = activityTrends,
        StatusBreakdown = statusBreakdown
      };

      return Ok(statistics);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting dashboard statistics");
      return StatusCode(500, new { message = "Internal server error" });
    }
  }

  /// <summary>
  /// Get user statistics
  /// </summary>
  [HttpGet("users")]
  public async Task<ActionResult> GetUserStatistics([FromQuery] int months = 6)
  {
    try
    {
      var now = DateTime.UtcNow;
      var monthlyData = new List<object>();

      for (int i = months - 1; i >= 0; i--)
      {
        var monthDate = now.AddMonths(-i);
        var monthStart = new DateTime(monthDate.Year, monthDate.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var monthEnd = monthStart.AddMonths(1);

        var newUsers = await _context.Users
          .Where(u => u.CreatedAt >= monthStart && u.CreatedAt < monthEnd)
          .CountAsync();

        var totalUsers = await _context.Users
          .Where(u => u.CreatedAt < monthEnd)
          .CountAsync();

        monthlyData.Add(new
        {
          year = monthStart.Year,
          month = monthStart.Month,
          monthName = monthStart.ToString("MMM yyyy"),
          newUsers = newUsers,
          totalUsers = totalUsers
        });
      }

      return Ok(monthlyData);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting user statistics");
      return StatusCode(500, new { message = "Internal server error" });
    }
  }

  /// <summary>
  /// Get listing statistics
  /// </summary>
  [HttpGet("listings")]
  public async Task<ActionResult> GetListingStatistics([FromQuery] int months = 6)
  {
    try
    {
      var now = DateTime.UtcNow;
      var monthlyData = new List<object>();

      for (int i = months - 1; i >= 0; i--)
      {
        var monthDate = now.AddMonths(-i);
        var monthStart = new DateTime(monthDate.Year, monthDate.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var monthEnd = monthStart.AddMonths(1);

        var newListings = await _context.Listings
          .Where(l => l.DeletedAt == null && l.CreatedAt >= monthStart && l.CreatedAt < monthEnd)
          .CountAsync();

        var approvedListings = await _context.Listings
          .Where(l => l.DeletedAt == null && l.CreatedAt >= monthStart && l.CreatedAt < monthEnd && l.Status == "published")
          .CountAsync();

        var rejectedListings = await _context.Listings
          .Where(l => l.DeletedAt == null && l.CreatedAt >= monthStart && l.CreatedAt < monthEnd && l.Status == "rejected")
          .CountAsync();

        monthlyData.Add(new
        {
          year = monthStart.Year,
          month = monthStart.Month,
          monthName = monthStart.ToString("MMM yyyy"),
          newListings = newListings,
          approvedListings = approvedListings,
          rejectedListings = rejectedListings
        });
      }

      return Ok(monthlyData);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting listing statistics");
      return StatusCode(500, new { message = "Internal server error" });
    }
  }
}

