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
      var firstDayOfMonth = new DateTime(now.Year, now.Month, 1);

      // Total users
      var totalUsers = await _context.Users.CountAsync();

      // New users this month
      var newUsersThisMonth = await _context.Users
        .Where(u => u.CreatedAt >= firstDayOfMonth)
        .CountAsync();

      // Total listings
      var totalListings = await _context.Listings.CountAsync();

      // Listings by status
      var pendingListings = await _context.Listings
        .Where(l => l.Status == "pending" || l.Status == "draft")
        .CountAsync();

      var approvedListings = await _context.Listings
        .Where(l => l.Status == "approved")
        .CountAsync();

      var rejectedListings = await _context.Listings
        .Where(l => l.Status == "rejected")
        .CountAsync();

      // New listings this month
      var newListingsThisMonth = await _context.Listings
        .Where(l => l.CreatedAt >= firstDayOfMonth)
        .CountAsync();

      // Total categories
      var totalCategories = await _context.Categories.CountAsync();

      // Category statistics
      var categoryStats = await _context.Categories
        .Select(c => new CategoryStatDto
        {
          CategoryId = c.Id,
          CategoryName = c.Name,
          ListingCount = _context.Listings.Count(l => l.CategoryId == c.Id),
          Percentage = totalListings > 0
            ? (decimal)_context.Listings.Count(l => l.CategoryId == c.Id) / totalListings * 100
            : 0
        })
        .OrderByDescending(cs => cs.ListingCount)
        .ToListAsync();

      // Monthly statistics (last 6 months)
      var monthlyStats = new List<MonthlyStatDto>();
      for (int i = 5; i >= 0; i--)
      {
        var monthStart = now.AddMonths(-i).Date;
        monthStart = new DateTime(monthStart.Year, monthStart.Month, 1);
        var monthEnd = monthStart.AddMonths(1);

        var newUsers = await _context.Users
          .Where(u => u.CreatedAt >= monthStart && u.CreatedAt < monthEnd)
          .CountAsync();

        var newListings = await _context.Listings
          .Where(l => l.CreatedAt >= monthStart && l.CreatedAt < monthEnd)
          .CountAsync();

        monthlyStats.Add(new MonthlyStatDto
        {
          Year = monthStart.Year,
          Month = monthStart.Month,
          NewUsers = newUsers,
          NewListings = newListings
        });
      }

      // Top posters
      var topPosters = await _context.Users
        .Include(u => u.Profile)
        .Select(u => new TopUserDto
        {
          UserId = u.Id,
          FullName = u.FullName,
          Email = u.Email,
          Picture = u.Profile != null ? u.Profile.AvatarUrl : null,
          ListingCount = _context.Listings.Count(l => l.UserId == u.Id)
        })
        .Where(u => u.ListingCount > 0)
        .OrderByDescending(u => u.ListingCount)
        .Take(10)
        .ToListAsync();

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
        TopPosters = topPosters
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
        var monthStart = now.AddMonths(-i).Date;
        monthStart = new DateTime(monthStart.Year, monthStart.Month, 1);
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
        var monthStart = now.AddMonths(-i).Date;
        monthStart = new DateTime(monthStart.Year, monthStart.Month, 1);
        var monthEnd = monthStart.AddMonths(1);

        var newListings = await _context.Listings
          .Where(l => l.CreatedAt >= monthStart && l.CreatedAt < monthEnd)
          .CountAsync();

        var approvedListings = await _context.Listings
          .Where(l => l.CreatedAt >= monthStart && l.CreatedAt < monthEnd && l.Status == "approved")
          .CountAsync();

        var rejectedListings = await _context.Listings
          .Where(l => l.CreatedAt >= monthStart && l.CreatedAt < monthEnd && l.Status == "rejected")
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

