using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Authorization;
using student_room_finder_api.Data;
using student_room_finder_api.DTOs.Admin;

namespace student_room_finder_api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = PolicyNames.RequireStaffOrAdminRole)]
public class StaffController : ControllerBase
{
  private readonly ApplicationDbContext _context;
  private readonly ILogger<StaffController> _logger;

  public StaffController(ApplicationDbContext context, ILogger<StaffController> logger)
  {
    _context = context;
    _logger = logger;
  }

  // ==================== LISTING APPROVAL ====================

  /// <summary>
  /// Get pending listings for approval
  /// </summary>
  [HttpGet("listings/pending")]
  public async Task<ActionResult<List<ListingListDto>>> GetPendingListings(
    [FromQuery] int page = 1,
    [FromQuery] int pageSize = 20)
  {
    try
    {
      var query = _context.Listings
        .Include(l => l.User)
        .Include(l => l.Category)
        .Include(l => l.ListingImages)
        .Where(l => l.Status == "pending" || l.Status == "draft");

      var totalListings = await query.CountAsync();
      var listings = await query
        .OrderBy(l => l.CreatedAt)
        .Skip((page - 1) * pageSize)
        .Take(pageSize)
        .Select(l => new ListingListDto
        {
          ListingId = l.Id,
          Title = l.Title,
          CategoryName = l.Category!.Name,
          City = l.City,
          District = l.District,
          RentPrice = l.RentPrice,
          Deposit = l.Deposit,
          Status = l.Status,
          CreatedAt = l.CreatedAt,
          UserId = l.UserId ?? Guid.Empty,
          UserFullName = l.User!.FullName,
          UserEmail = l.User.Email,
          ThumbnailUrl = l.ListingImages.FirstOrDefault() != null ? l.ListingImages.First().ImageUrl : null
        })
        .ToListAsync();

      Response.Headers.Add("X-Total-Count", totalListings.ToString());
      Response.Headers.Add("X-Page", page.ToString());
      Response.Headers.Add("X-Page-Size", pageSize.ToString());

      return Ok(listings);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting pending listings");
      return StatusCode(500, new { message = "Internal server error" });
    }
  }

  /// <summary>
  /// Approve or reject a listing
  /// </summary>
  [HttpPut("listings/approve")]
  [Authorize(Policy = PolicyNames.CanApproveListings)]
  public async Task<ActionResult> ApproveListing([FromBody] ApproveListingRequest request)
  {
    try
    {
      var listing = await _context.Listings.FindAsync(request.ListingId);

      if (listing == null)
      {
        return NotFound(new { message = "Listing not found" });
      }

      listing.Status = request.IsApproved ? "approved" : "rejected";
      listing.UpdatedAt = DateTime.UtcNow;

      await _context.SaveChangesAsync();

      _logger.LogInformation(
        "Listing {ListingId} {Status} by staff. Note: {Note}",
        request.ListingId,
        request.IsApproved ? "approved" : "rejected",
        request.Note ?? "N/A");

      return Ok(new
      {
        message = request.IsApproved ? "Listing approved successfully" : "Listing rejected successfully",
        status = listing.Status
      });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error approving/rejecting listing {ListingId}", request.ListingId);
      return StatusCode(500, new { message = "Internal server error" });
    }
  }

  /// <summary>
  /// Get all listings (staff can view all)
  /// </summary>
  [HttpPost("listings/search")]
  [Authorize(Policy = PolicyNames.CanViewAllListings)]
  public async Task<ActionResult<List<ListingListDto>>> GetAllListings([FromBody] ListingFilterRequest request)
  {
    try
    {
      var query = _context.Listings
        .Include(l => l.User)
        .Include(l => l.Category)
        .Include(l => l.ListingImages)
        .AsQueryable();

      // Apply filters
      if (!string.IsNullOrWhiteSpace(request.Status))
      {
        query = query.Where(l => l.Status == request.Status);
      }

      if (request.CategoryId.HasValue)
      {
        query = query.Where(l => l.CategoryId == request.CategoryId.Value);
      }

      if (request.UserId.HasValue)
      {
        query = query.Where(l => l.UserId == request.UserId);
      }

      if (!string.IsNullOrWhiteSpace(request.City))
      {
        query = query.Where(l => l.City!.Contains(request.City));
      }

      if (request.FromDate.HasValue)
      {
        query = query.Where(l => l.CreatedAt >= request.FromDate.Value);
      }

      if (request.ToDate.HasValue)
      {
        query = query.Where(l => l.CreatedAt <= request.ToDate.Value);
      }

      var totalListings = await query.CountAsync();
      var listings = await query
        .OrderByDescending(l => l.CreatedAt)
        .Skip((request.Page - 1) * request.PageSize)
        .Take(request.PageSize)
        .Select(l => new ListingListDto
        {
          ListingId = l.Id,
          Title = l.Title,
          CategoryName = l.Category!.Name,
          City = l.City,
          District = l.District,
          RentPrice = l.RentPrice,
          Deposit = l.Deposit,
          Status = l.Status,
          CreatedAt = l.CreatedAt,
          UserId = l.UserId ?? Guid.Empty,
          UserFullName = l.User!.FullName,
          UserEmail = l.User.Email,
          ThumbnailUrl = l.ListingImages.FirstOrDefault() != null ? l.ListingImages.First().ImageUrl : null
        })
        .ToListAsync();

      Response.Headers.Add("X-Total-Count", totalListings.ToString());
      Response.Headers.Add("X-Page", request.Page.ToString());
      Response.Headers.Add("X-Page-Size", request.PageSize.ToString());

      return Ok(listings);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting all listings");
      return StatusCode(500, new { message = "Internal server error" });
    }
  }

  /// <summary>
  /// Hide or delete listing (staff can manage if assigned)
  /// </summary>
  [HttpDelete("listings/{listingId}")]
  [Authorize(Policy = PolicyNames.CanDeleteAnyListing)]
  public async Task<ActionResult> DeleteListing(Guid listingId, [FromBody] DeleteListingRequest? request = null)
  {
    try
    {
      var listing = await _context.Listings
        .Include(l => l.ListingImages)
        .FirstOrDefaultAsync(l => l.Id == listingId);

      if (listing == null)
      {
        return NotFound(new { message = "Listing not found" });
      }

      // Delete listing images
      _context.ListingImages.RemoveRange(listing.ListingImages);

      // Delete listing
      _context.Listings.Remove(listing);
      await _context.SaveChangesAsync();

      _logger.LogInformation("Staff deleted listing {ListingId}. Reason: {Reason}",
        listingId,
        request?.Reason ?? "N/A");

      return Ok(new { message = "Listing deleted successfully" });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error deleting listing {ListingId}", listingId);
      return StatusCode(500, new { message = "Internal server error" });
    }
  }
}

