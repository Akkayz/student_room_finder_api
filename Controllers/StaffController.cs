using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Authorization;
using student_room_finder_api.Data;
using student_room_finder_api.DTOs.Admin;
using student_room_finder_api.Models;
using student_room_finder_api.Services;

namespace student_room_finder_api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = PolicyNames.RequireStaffOrAdminRole)]
public class StaffController : ControllerBase
{
  private readonly ApplicationDbContext _context;
  private readonly ILogger<StaffController> _logger;
  private readonly IAuditService _auditService;

  public StaffController(
    ApplicationDbContext context, 
    ILogger<StaffController> logger,
    IAuditService auditService)
  {
    _context = context;
    _logger = logger;
    _auditService = auditService;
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
  /// Duyệt bài đăng (Approve listing)
  /// </summary>
  [HttpPost("listings/approve")]
  [Authorize(Policy = PolicyNames.CanApproveListings)]
  public async Task<ActionResult<ListingReviewResponse>> ApproveListing([FromBody] ApproveListingRequest request)
  {
    try
    {
      var listing = await _context.Listings
        .Include(l => l.User)
        .FirstOrDefaultAsync(l => l.Id == request.ListingId);

      if (listing == null)
      {
        return NotFound(new { message = "Listing not found" });
      }

      // Get current reviewer ID
      var reviewerId = Guid.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);

      // Capture old status for audit
      var oldStatus = listing.Status;

      // Update listing status
      listing.Status = "published";
      listing.UpdatedAt = DateTime.UtcNow;

      // Create listing review record
      var listingReview = new ListingReview
      {
        ListingId = request.ListingId,
        ReviewerId = reviewerId,
        Action = "approved",
        CreatedAt = DateTime.UtcNow
      };

      _context.ListingReviews.Add(listingReview);

      // Create notification for listing owner
      if (listing.UserId.HasValue)
      {
        var notification = new Notification
        {
          UserId = listing.UserId.Value,
          Type = "listing_approved",
          Title = "Bài đăng đã được duyệt",
          Message = $"Bài đăng '{listing.Title}' của bạn đã được duyệt và đang hiển thị công khai.",
          RelatedType = "listing",
          RelatedId = listing.Id,
          ActionUrl = $"/my-listings",
          IsRead = false,
          CreatedAt = DateTime.UtcNow
        };

        _context.Notifications.Add(notification);
      }

      await _context.SaveChangesAsync();

      // Audit log for listing approval
      await _auditService.LogAsync(
        AuditActions.ListingApproved,
        AuditActions.EntityTypes.Listing,
        listing.Id,
        new { status = oldStatus, title = listing.Title },
        new { status = "published" });

      _logger.LogInformation("Approved listing {ListingId} by staff {ReviewerId}", request.ListingId, reviewerId);

      return Ok(new ListingReviewResponse
      {
        Success = true,
        Message = "Listing approved successfully",
        NewStatus = "published"
      });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error approving listing {ListingId}", request.ListingId);
      return StatusCode(500, new { message = "Internal server error" });
    }
  }

  /// <summary>
  /// Từ chối bài đăng (Reject listing)
  /// </summary>
  [HttpPost("listings/reject")]
  [Authorize(Policy = PolicyNames.CanApproveListings)]
  public async Task<ActionResult<ListingReviewResponse>> RejectListing([FromBody] RejectListingRequest request)
  {
    try
    {
      if (string.IsNullOrWhiteSpace(request.Reason))
      {
        return BadRequest(new { message = "Reason is required for rejection" });
      }

      var listing = await _context.Listings
        .Include(l => l.User)
        .FirstOrDefaultAsync(l => l.Id == request.ListingId);

      if (listing == null)
      {
        return NotFound(new { message = "Listing not found" });
      }

      // Get current reviewer ID
      var reviewerId = Guid.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);

      // Capture old status for audit
      var oldStatus = listing.Status;

      // Update listing status
      listing.Status = "rejected";
      listing.UpdatedAt = DateTime.UtcNow;

      // Create listing review record
      var listingReview = new ListingReview
      {
        ListingId = request.ListingId,
        ReviewerId = reviewerId,
        Action = "rejected",
        Reason = request.Reason,
        CreatedAt = DateTime.UtcNow
      };

      _context.ListingReviews.Add(listingReview);

      // Create notification for listing owner
      if (listing.UserId.HasValue)
      {
        var notification = new Notification
        {
          UserId = listing.UserId.Value,
          Type = "listing_rejected",
          Title = "Bài đăng bị từ chối",
          Message = $"Bài đăng '{listing.Title}' của bạn đã bị từ chối. Lý do: {request.Reason}",
          RelatedType = "listing",
          RelatedId = listing.Id,
          ActionUrl = $"/my-listings",
          IsRead = false,
          CreatedAt = DateTime.UtcNow
        };

        _context.Notifications.Add(notification);
      }

      await _context.SaveChangesAsync();

      // Audit log for listing rejection
      await _auditService.LogAsync(
        AuditActions.ListingRejected,
        AuditActions.EntityTypes.Listing,
        listing.Id,
        new { status = oldStatus, title = listing.Title },
        new { status = "rejected", reason = request.Reason });

      _logger.LogInformation("Rejected listing {ListingId} by staff {ReviewerId}. Reason: {Reason}",
        request.ListingId, reviewerId, request.Reason);

      return Ok(new ListingReviewResponse
      {
        Success = true,
        Message = "Listing rejected successfully",
        NewStatus = "rejected"
      });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error rejecting listing {ListingId}", request.ListingId);
      return StatusCode(500, new { message = "Internal server error" });
    }
  }

  /// <summary>
  /// Ẩn bài đăng (Hide listing) - chỉ cho phép khi status = published
  /// </summary>
  [HttpPost("listings/hide")]
  [Authorize(Policy = PolicyNames.CanApproveListings)]
  public async Task<ActionResult<ListingReviewResponse>> HideListing([FromBody] HideListingRequest request)
  {
    try
    {
      if (string.IsNullOrWhiteSpace(request.Reason))
      {
        return BadRequest(new { message = "Reason is required for hiding" });
      }

      var listing = await _context.Listings
        .Include(l => l.User)
        .FirstOrDefaultAsync(l => l.Id == request.ListingId);

      if (listing == null)
      {
        return NotFound(new { message = "Listing not found" });
      }

      // IMPORTANT: Only allow hiding if status is 'published'
      if (listing.Status != "published")
      {
        return BadRequest(new { message = $"Cannot hide listing. Only published listings can be hidden. Current status: {listing.Status}" });
      }

      // Get current reviewer ID
      var reviewerId = Guid.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);

      // Update listing status and save hidden reason
      listing.Status = "hidden";
      listing.HiddenReason = request.Reason; // Store hidden reason
      listing.UpdatedAt = DateTime.UtcNow;

      // Create listing review record
      var listingReview = new ListingReview
      {
        ListingId = request.ListingId,
        ReviewerId = reviewerId,
        Action = "hidden",
        Reason = request.Reason,
        CreatedAt = DateTime.UtcNow
      };

      _context.ListingReviews.Add(listingReview);

      // Create notification for listing owner
      if (listing.UserId.HasValue)
      {
        var notification = new Notification
        {
          UserId = listing.UserId.Value,
          Type = "listing_hidden",
          Title = "Bài đăng đã bị ẩn",
          Message = $"Bài đăng '{listing.Title}' của bạn đã bị ẩn. Lý do: {request.Reason}",
          RelatedType = "listing",
          RelatedId = listing.Id,
          ActionUrl = $"/my-listings",
          IsRead = false,
          CreatedAt = DateTime.UtcNow
        };

        _context.Notifications.Add(notification);
      }

      await _context.SaveChangesAsync();

      // Audit log
      await _auditService.LogAsync(
        AuditActions.ListingHidden,
        AuditActions.EntityTypes.Listing,
        listing.Id,
        new { status = "published", title = listing.Title },
        new { status = "hidden", reason = request.Reason });

      _logger.LogInformation("Hidden listing {ListingId} by staff {ReviewerId}. Reason: {Reason}",
        request.ListingId, reviewerId, request.Reason);

      return Ok(new ListingReviewResponse
      {
        Success = true,
        Message = "Listing hidden successfully",
        NewStatus = "hidden"
      });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error hiding listing {ListingId}", request.ListingId);
      return StatusCode(500, new { message = "Internal server error" });
    }
  }

  /// <summary>
  /// Gỡ ẩn bài đăng (Unhide listing) - chuyển từ hidden về published
  /// </summary>
  [HttpPost("listings/unhide")]
  [Authorize(Policy = PolicyNames.CanApproveListings)]
  public async Task<ActionResult<ListingReviewResponse>> UnhideListing([FromBody] UnhideListingRequest request)
  {
    try
    {
      var listing = await _context.Listings
        .Include(l => l.User)
        .FirstOrDefaultAsync(l => l.Id == request.ListingId);

      if (listing == null)
      {
        return NotFound(new { message = "Listing not found" });
      }

      // Only allow unhiding if status is 'hidden'
      if (listing.Status != "hidden")
      {
        return BadRequest(new { message = $"Cannot unhide listing. Only hidden listings can be unhidden. Current status: {listing.Status}" });
      }

      // Get current reviewer ID
      var reviewerId = Guid.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value);

      // Update listing status back to 'published'
      listing.Status = "published";
      listing.HiddenReason = null; // Clear hidden reason
      listing.UpdatedAt = DateTime.UtcNow;

      // Create listing review record
      var listingReview = new ListingReview
      {
        ListingId = request.ListingId,
        ReviewerId = reviewerId,
        Action = "unhidden", // New action type
        CreatedAt = DateTime.UtcNow
      };

      _context.ListingReviews.Add(listingReview);

      // Create notification for listing owner
      if (listing.UserId.HasValue)
      {
        var notification = new Notification
        {
          UserId = listing.UserId.Value,
          Type = "system",
          Title = "Bài đăng đã được gỡ ẩn",
          Message = $"Bài đăng '{listing.Title}' của bạn đã được gỡ ẩn và đang hiển thị công khai trở lại.",
          RelatedType = "listing",
          RelatedId = listing.Id,
          ActionUrl = $"/my-listings",
          IsRead = false,
          CreatedAt = DateTime.UtcNow
        };

        _context.Notifications.Add(notification);
      }

      await _context.SaveChangesAsync();

      // Audit log
      await _auditService.LogAsync(
        AuditActions.ListingUnhidden,
        AuditActions.EntityTypes.Listing,
        listing.Id,
        new { status = "hidden", title = listing.Title },
        new { status = "published" });

      _logger.LogInformation("Unhidden listing {ListingId} by staff {ReviewerId}", request.ListingId, reviewerId);

      return Ok(new ListingReviewResponse
      {
        Success = true,
        Message = "Listing unhidden successfully",
        NewStatus = "published"
      });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error unhiding listing {ListingId}", request.ListingId);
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

      // Handle deleted listings filter separately
      if (request.Status == "deleted")
      {
        // Show only soft-deleted listings (DeletedAt IS NOT NULL)
        query = query.Where(l => l.DeletedAt != null);
      }
      else
      {
        // By default, exclude deleted listings AND draft listings
        query = query.Where(l => l.DeletedAt == null && l.Status != "draft");
        
        // Apply status filter for non-deleted listings
        if (!string.IsNullOrWhiteSpace(request.Status))
        {
          query = query.Where(l => l.Status == request.Status);
        }
      }

      if (request.CategoryId.HasValue)
      {
        query = query.Where(l => l.CategoryId == request.CategoryId.Value);
      }

      if (request.UserId.HasValue)
      {
        query = query.Where(l => l.UserId == request.UserId);
      }

      if (!string.IsNullOrWhiteSpace(request.UserSearch))
      {
        var searchTerm = request.UserSearch.ToLower();
        query = query.Where(l => l.User != null && 
          (l.User.FullName.ToLower().Contains(searchTerm) || 
           l.User.Email.ToLower().Contains(searchTerm)));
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
  /// Get listing detail for Staff (includes deleted listings)
  /// </summary>
  [HttpGet("listings/{id}/detail")]
  [Authorize(Policy = PolicyNames.CanViewAllListings)]
  public async Task<ActionResult> GetListingDetail(Guid id)
  {
    try
    {
      var listing = await _context.Listings
        .Include(l => l.Category)
        .Include(l => l.User)
          .ThenInclude(u => u.Profile)
        .Include(l => l.ListingImages)
        .FirstOrDefaultAsync(l => l.Id == id); // NO DeletedAt filter - show all listings

      if (listing == null)
      {
        return NotFound(new { message = "Không tìm thấy bài đăng" });
      }

      // Get latest rejection reason if status is rejected
      string? rejectionReason = null;
      DateTime? rejectionDate = null;
      
      if (listing.Status == "rejected")
      {
        var latestRejection = await _context.ListingReviews
          .Where(r => r.ListingId == id && r.Action == "rejected")
          .OrderByDescending(r => r.CreatedAt)
          .FirstOrDefaultAsync();
        
        if (latestRejection != null)
        {
          rejectionReason = latestRejection.Reason;
          rejectionDate = latestRejection.CreatedAt;
        }
      }

      var listingDto = new
      {
        id = listing.Id,
        categoryId = listing.CategoryId,
        categoryName = listing.Category?.Name,
        title = listing.Title,
        description = listing.Description,
        city = listing.City,
        ward = listing.Ward,
        street = listing.Street,
        streetNumber = listing.StreetNumber,
        area = listing.Area,
        rentPrice = listing.RentPrice,
        deposit = listing.Deposit,
        imageUrls = listing.ImageUrls,
        status = listing.Status,
        hiddenReason = listing.HiddenReason, // Include hidden reason
        createdAt = listing.CreatedAt,
        updatedAt = listing.UpdatedAt,
        deletedAt = listing.DeletedAt, // Include deleted timestamp
        rejectionReason,
        rejectionDate,
        user = listing.User != null ? new
        {
          id = listing.User.Id,
          username = listing.User.FullName,
          fullName = listing.User.FullName,
          email = listing.User.Email,
          phone = listing.User.Phone,
          picture = listing.User.Profile?.AvatarUrl,
          createdAt = listing.User.CreatedAt
        } : null
      };

      return Ok(listingDto);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting listing {Id}", id);
      return StatusCode(500, new { message = "Lỗi khi lấy thông tin bài đăng" });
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

  // ==================== USER REPORTS MANAGEMENT ====================

  /// <summary>
  /// Get all user reports with filters (Staff access)
  /// </summary>
  [HttpGet("reports")]
  public async Task<ActionResult<GetReportsResponse>> GetAllReports(
    [FromQuery] int page = 1,
    [FromQuery] int pageSize = 20,
    [FromQuery] string? status = null,
    [FromQuery] string? reasonType = null,
    [FromQuery] string? source = null) // source: "user" | "listing" | null
  {
    try
    {
      // Combine UserReports and ListingReports into a single unified response
      var userQuery = _context.UserReports
        .Include(r => r.Reporter)
          .ThenInclude(u => u!.Profile)
        .Include(r => r.ReportedUser)
          .ThenInclude(u => u!.Profile)
        .Include(r => r.Conversation)
          .ThenInclude(c => c!.Listing)
        .AsQueryable();

      var listingQuery = _context.ListingReports
        .Include(r => r.Reporter)
          .ThenInclude(u => u!.Profile)
        .Include(r => r.ReportedUser)
          .ThenInclude(u => u!.Profile)
        .Include(r => r.Listing)
        .AsQueryable();

      // Apply filters to both queries
      if (!string.IsNullOrWhiteSpace(status))
      {
        userQuery = userQuery.Where(r => r.Status == status);
        listingQuery = listingQuery.Where(r => r.Status == status);
      }

      if (!string.IsNullOrWhiteSpace(reasonType))
      {
        userQuery = userQuery.Where(r => r.ReasonType == reasonType);
        listingQuery = listingQuery.Where(r => r.ReasonType == reasonType);
      }

      // Apply source filter if provided
      if (!string.IsNullOrWhiteSpace(source))
      {
        source = source.ToLower();
        if (source == "user")
        {
          listingQuery = listingQuery.Where(r => false);
        }
        else if (source == "listing")
        {
          userQuery = userQuery.Where(r => false);
        }
      }

      var userCount = await userQuery.CountAsync();
      var listingCount = await listingQuery.CountAsync();
      var totalCount = userCount + listingCount;
      var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);

      var userReportsData = await userQuery
        .Select(r => new
        {
          r.Id,
          r.ReporterId,
          ReporterName = r.Reporter!.FullName ?? "Unknown",
          ReporterAvatar = r.Reporter.Profile != null ? r.Reporter.Profile.AvatarUrl : null,
          ReportedUserId = (Guid?)r.ReportedUserId,
          ReportedUserName = r.ReportedUser!.FullName ?? "Unknown",
          ReportedUserAvatar = r.ReportedUser.Profile != null ? r.ReportedUser.Profile.AvatarUrl : null,
          ConversationId = (Guid?)r.ConversationId,
          ConversationTitle = r.Conversation != null && r.Conversation.Listing != null
            ? r.Conversation.Listing.Title
            : null,
          ReportType = "user",
          r.ReasonType,
          r.ReasonText,
          r.Status,
          r.AdminNotes,
          r.CreatedAt,
          r.UpdatedAt
        })
        .ToListAsync();

      var listingReportsData = await listingQuery
        .Select(r => new
        {
          r.Id,
          r.ReporterId,
          ReporterName = r.Reporter!.FullName ?? "Unknown",
          ReporterAvatar = r.Reporter.Profile != null ? r.Reporter.Profile.AvatarUrl : null,
          r.ReportedUserId,
          ReportedUserName = r.ReportedUser!.FullName ?? "Unknown",
          ReportedUserAvatar = r.ReportedUser.Profile != null ? r.ReportedUser.Profile.AvatarUrl : null,
          ConversationId = (Guid?)r.ListingId,
          ConversationTitle = r.Listing != null ? r.Listing.Title : null,
          ReportType = "listing",
          r.ReasonType,
          r.ReasonText,
          r.Status,
          r.AdminNotes,
          r.CreatedAt,
          r.UpdatedAt
        })
        .ToListAsync();

      // Combine, order and paginate
      var combined = userReportsData.Concat(listingReportsData)
        .OrderByDescending(r => r.CreatedAt)
        .ToList();

      var pageData = combined
        .Skip((page - 1) * pageSize)
        .Take(pageSize)
        .ToList();

      var reports = pageData.Select(r => new UserReportDto
      {
        Id = r.Id,
        ReporterId = r.ReporterId,
        ReporterName = r.ReporterName,
        ReporterAvatar = r.ReporterAvatar,
        ReportedUserId = r.ReportedUserId ?? Guid.Empty,
        ReportedUserName = r.ReportedUserName,
        ReportedUserAvatar = r.ReportedUserAvatar,
        ConversationId = r.ConversationId,
        ConversationTitle = r.ConversationTitle,
        ReportType = r.ReportType,
        ReasonType = r.ReasonType,
        ReasonText = r.ReasonText,
        Status = r.Status,
        AdminNotes = r.AdminNotes,
        CreatedAt = r.CreatedAt,
        UpdatedAt = r.UpdatedAt
      }).ToList();

      Response.Headers.Add("X-Total-Count", totalCount.ToString());
      Response.Headers.Add("X-Page", page.ToString());
      Response.Headers.Add("X-Page-Size", pageSize.ToString());
      Response.Headers.Add("X-Total-Pages", totalPages.ToString());

      return Ok(new GetReportsResponse
      {
        Reports = reports,
        TotalCount = totalCount,
        Page = page,
        PageSize = pageSize,
        TotalPages = totalPages
      });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting all reports");
      return StatusCode(500, new { message = "Lỗi khi lấy danh sách báo cáo" });
    }
  }

  /// <summary>
  /// Get report details by ID (Staff access)
  /// </summary>
  [HttpGet("reports/{reportId}")]
  public async Task<ActionResult<UserReportDto>> GetReportById(Guid reportId)
  {
    try
    {
      // Try user report first
      var userReport = await _context.UserReports
        .Include(r => r.Reporter)
          .ThenInclude(u => u!.Profile)
        .Include(r => r.ReportedUser)
          .ThenInclude(u => u!.Profile)
        .Include(r => r.Conversation)
          .ThenInclude(c => c!.Listing)
        .FirstOrDefaultAsync(r => r.Id == reportId);

      if (userReport != null)
      {
        var reportDto = new UserReportDto
        {
          Id = userReport.Id,
          ReporterId = userReport.ReporterId,
          ReporterName = userReport.Reporter?.FullName ?? "Unknown",
          ReporterAvatar = userReport.Reporter?.Profile?.AvatarUrl,
          ReportedUserId = userReport.ReportedUserId,
          ReportedUserName = userReport.ReportedUser?.FullName ?? "Unknown",
          ReportedUserAvatar = userReport.ReportedUser?.Profile?.AvatarUrl,
          ConversationId = userReport.ConversationId,
          ConversationTitle = userReport.Conversation?.Listing?.Title,
          ReportType = "user",
          ReasonType = userReport.ReasonType,
          ReasonText = userReport.ReasonText,
          Status = userReport.Status,
          AdminNotes = userReport.AdminNotes,
          CreatedAt = userReport.CreatedAt,
          UpdatedAt = userReport.UpdatedAt
        };

        return Ok(reportDto);
      }

      // Try listing report
      var listingReport = await _context.ListingReports
        .Include(r => r.Reporter)
          .ThenInclude(u => u!.Profile)
        .Include(r => r.ReportedUser)
          .ThenInclude(u => u!.Profile)
        .Include(r => r.Listing)
        .FirstOrDefaultAsync(r => r.Id == reportId);

      if (listingReport == null)
      {
        return NotFound(new { message = "Không tìm thấy báo cáo" });
      }

      var listingDto = new UserReportDto
      {
        Id = listingReport.Id,
        ReporterId = listingReport.ReporterId,
        ReporterName = listingReport.Reporter?.FullName ?? "Unknown",
        ReporterAvatar = listingReport.Reporter?.Profile?.AvatarUrl,
        ReportedUserId = listingReport.ReportedUserId ?? Guid.Empty,
        ReportedUserName = listingReport.ReportedUser?.FullName ?? "Unknown",
        ReportedUserAvatar = listingReport.ReportedUser?.Profile?.AvatarUrl,
        ConversationId = listingReport.ListingId,
        ConversationTitle = listingReport.Listing?.Title,
        ReportType = "listing",
        ReasonType = listingReport.ReasonType,
        ReasonText = listingReport.ReasonText,
        Status = listingReport.Status,
        AdminNotes = listingReport.AdminNotes,
        CreatedAt = listingReport.CreatedAt,
        UpdatedAt = listingReport.UpdatedAt
      };

      return Ok(listingDto);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting report {ReportId}", reportId);
      return StatusCode(500, new { message = "Lỗi khi lấy thông tin báo cáo" });
    }
  }

  /// <summary>
  /// Update report status (Staff access)
  /// </summary>
  [HttpPut("reports/{reportId}/status")]
  public async Task<ActionResult> UpdateReportStatus(
    Guid reportId,
    [FromBody] UpdateReportStatusRequest request)
  {
    try
    {
      var validStatuses = new[] { "pending", "reviewed", "resolved", "rejected" };
      if (!validStatuses.Contains(request.Status.ToLower()))
      {
        return BadRequest(new { message = "Trạng thái không hợp lệ" });
      }

      // Try user report first
      var userReport = await _context.UserReports.FirstOrDefaultAsync(r => r.Id == reportId);
      if (userReport != null)
      {
        userReport.Status = request.Status.ToLower();
        userReport.AdminNotes = request.AdminNotes?.Trim();
        userReport.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        _logger.LogInformation("UserReport {ReportId} status updated to {Status} by Staff", reportId, request.Status);
        return Ok(new { message = "Cập nhật trạng thái thành công" });
      }

      // Try listing report
      var listingReport = await _context.ListingReports.FirstOrDefaultAsync(r => r.Id == reportId);
      if (listingReport != null)
      {
        listingReport.Status = request.Status.ToLower();
        listingReport.AdminNotes = request.AdminNotes?.Trim();
        listingReport.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        _logger.LogInformation("ListingReport {ReportId} status updated to {Status} by Staff", reportId, request.Status);
        return Ok(new { message = "Cập nhật trạng thái thành công" });
      }

      return NotFound(new { message = "Không tìm thấy báo cáo" });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error updating report status {ReportId}", reportId);
      return StatusCode(500, new { message = "Lỗi khi cập nhật trạng thái" });
    }
  }

  // ==================== REPORT ACTIONS (STAFF LIMITED) ====================

  /// <summary>
  /// Handle report with limited actions (Staff: warning, hide content)
  /// </summary>
  [HttpPost("reports/{reportId}/action")]
  public async Task<ActionResult> HandleReportAction(Guid reportId, [FromBody] StaffReportActionRequest request)
  {
    try
    {
      var validActions = new[] { "warning", "hide_content", "ban_chat_7days", "ban_post_7days" };
      if (!validActions.Contains(request.Action.ToLower()))
      {
        return BadRequest(new { message = "Action không hợp lệ. Staff chỉ có thể: warning, hide_content, ban_chat_7days, ban_post_7days" });
      }

      // Try listing report first
      var listingReport = await _context.ListingReports
        .Include(r => r.Listing)
        .Include(r => r.ReportedUser)
        .FirstOrDefaultAsync(r => r.Id == reportId);

      if (listingReport != null)
      {
        return await HandleListingReportAction(listingReport, request);
      }

      // Try user report
      var userReport = await _context.UserReports
        .Include(r => r.ReportedUser)
        .Include(r => r.Conversation)
          .ThenInclude(c => c!.Listing)
        .FirstOrDefaultAsync(r => r.Id == reportId);

      if (userReport != null)
      {
        return await HandleUserReportAction(userReport, request);
      }

      return NotFound(new { message = "Không tìm thấy báo cáo" });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error handling report action {ReportId}", reportId);
      return StatusCode(500, new { message = "Lỗi khi xử lý báo cáo" });
    }
  }

  /// <summary>
  /// Resolve listing report (alias endpoint for frontend compatibility)
  /// </summary>
  [HttpPost("listing-reports/{reportId}/resolve")]
  public async Task<ActionResult> ResolveListingReport(Guid reportId, [FromBody] StaffReportActionRequest request)
  {
    try
    {
      var validActions = new[] { "warning", "hide_content", "hide_listing" };
      if (!validActions.Contains(request.Action.ToLower()))
      {
        return BadRequest(new { message = "Action không hợp lệ. Staff chỉ có thể: warning, hide_content, hide_listing" });
      }

      var listingReport = await _context.ListingReports
        .Include(r => r.Listing)
        .Include(r => r.ReportedUser)
        .FirstOrDefaultAsync(r => r.Id == reportId);

      if (listingReport == null)
        return NotFound(new { message = "Không tìm thấy báo cáo" });

      return await HandleListingReportAction(listingReport, request);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error resolving listing report {ReportId}", reportId);
      return StatusCode(500, new { message = "Lỗi khi xử lý báo cáo" });
    }
  }

  /// <summary>
  /// Resolve user report (alias endpoint for frontend compatibility)
  /// </summary>
  [HttpPost("user-reports/{reportId}/resolve")]
  public async Task<ActionResult> ResolveUserReport(Guid reportId, [FromBody] StaffReportActionRequest request)
  {
    try
    {
      var validActions = new[] { "warning", "hide_content", "ban_chat_7days", "ban_post_7days" };
      if (!validActions.Contains(request.Action.ToLower()))
      {
        return BadRequest(new { message = "Action không hợp lệ. Staff chỉ có thể: warning, hide_content, ban_chat_7days, ban_post_7days" });
      }

      var userReport = await _context.UserReports
        .Include(r => r.ReportedUser)
        .Include(r => r.Conversation)
          .ThenInclude(c => c!.Listing)
        .FirstOrDefaultAsync(r => r.Id == reportId);

      if (userReport == null)
        return NotFound(new { message = "Không tìm thấy báo cáo" });

      return await HandleUserReportAction(userReport, request);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error resolving user report {ReportId}", reportId);
      return StatusCode(500, new { message = "Lỗi khi xử lý báo cáo" });
    }
  }

  /// <summary>
  /// Escalate report to Admin (Staff can escalate when needs higher authority)
  /// </summary>
  [HttpPost("reports/{reportId}/escalate")]
  public async Task<ActionResult> EscalateReport(Guid reportId, [FromBody] EscalateReportRequest request)
  {
    try
    {
      var staffId = Guid.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value!);

      if (string.IsNullOrWhiteSpace(request.Reason))
        return BadRequest(new { message = "Vui lòng nhập lý do escalate" });

      var validSeverities = new[] { "critical", "high", "medium" };
      if (!validSeverities.Contains(request.Severity.ToLower()))
        return BadRequest(new { message = "Severity không hợp lệ. Chọn: critical, high, medium" });

      // Try to find report (user or listing)
      var userReport = await _context.UserReports.FindAsync(reportId);
      var listingReport = await _context.ListingReports.FindAsync(reportId);

      if (userReport == null && listingReport == null)
        return NotFound(new { message = "Không tìm thấy báo cáo" });

      // Update escalation status
      if (userReport != null)
      {
        if (userReport.IsEscalated)
          return BadRequest(new { message = "Báo cáo này đã được escalate rồi" });

        userReport.IsEscalated = true;
        userReport.EscalatedBy = staffId;
        userReport.EscalatedAt = DateTime.UtcNow;
        userReport.EscalationReason = request.Reason;
        userReport.EscalationSeverity = request.Severity.ToLower();
        userReport.Status = "escalated";
        userReport.UpdatedAt = DateTime.UtcNow;
      }
      else if (listingReport != null)
      {
        if (listingReport.IsEscalated)
          return BadRequest(new { message = "Báo cáo này đã được escalate rồi" });

        listingReport.IsEscalated = true;
        listingReport.EscalatedBy = staffId;
        listingReport.EscalatedAt = DateTime.UtcNow;
        listingReport.EscalationReason = request.Reason;
        listingReport.EscalationSeverity = request.Severity.ToLower();
        listingReport.Status = "escalated";
        listingReport.UpdatedAt = DateTime.UtcNow;
      }

      await _context.SaveChangesAsync();

      // Create notification for all Admins
      var adminRoleId = await _context.Roles
        .Where(r => r.Name == "Admin")
        .Select(r => r.Id)
        .FirstOrDefaultAsync();

      if (adminRoleId != 0)
      {
        var adminUserIds = await _context.UserRoles
          .Where(ur => ur.RoleId == adminRoleId)
          .Select(ur => ur.UserId)
          .ToListAsync();

        var severityEmoji = request.Severity.ToLower() switch
        {
          "critical" => "🔴",
          "high" => "🟠",
          _ => "🟡"
        };

        var reportType = userReport != null ? "người dùng" : "bài đăng";

        foreach (var adminId in adminUserIds)
        {
          var notification = new Notification
          {
            UserId = adminId,
            Type = "report_escalated",
            Title = $"{severityEmoji} Báo cáo {reportType} cần xử lý khẩn cấp",
            Message = $"Nhân viên đã escalate báo cáo cần sự can thiệp của Admin.\n\nMức độ: {request.Severity.ToUpper()}\nLý do: {request.Reason}\n\n{request.AdditionalNotes ?? ""}",
            RelatedType = userReport != null ? "user_report" : "listing_report",
            RelatedId = reportId,
            ActionUrl = $"/admin/reports/{reportId}",
            IsRead = false,
            CreatedAt = DateTime.UtcNow
          };
          _context.Notifications.Add(notification);
        }

        await _context.SaveChangesAsync();
      }

      // Audit log
      await _auditService.LogAsync(
        "ReportEscalated",
        userReport != null ? AuditActions.EntityTypes.UserReport : AuditActions.EntityTypes.ListingReport,
        reportId,
        new { status = "pending", isEscalated = false },
        new { status = "escalated", isEscalated = true, severity = request.Severity, reason = request.Reason });

      _logger.LogInformation("Staff {StaffId} escalated report {ReportId} to Admin. Severity: {Severity}",
        staffId, reportId, request.Severity);

      return Ok(new 
      { 
        message = "Đã escalate báo cáo lên Admin thành công. Admin sẽ nhận được thông báo.",
        severity = request.Severity,
        escalatedAt = DateTime.UtcNow
      });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error escalating report {ReportId}", reportId);
      return StatusCode(500, new { message = "Lỗi khi escalate báo cáo" });
    }
  }

  private async Task<ActionResult> HandleListingReportAction(ListingReport report, StaffReportActionRequest request)
  {
    var listing = report.Listing;
    if (listing == null)
      return NotFound(new { message = "Không tìm thấy bài đăng" });

    // Prevent re-processing a report that's already resolved
    if (string.Equals(report.Status, "resolved", StringComparison.OrdinalIgnoreCase))
    {
      return BadRequest(new { message = "Báo cáo đã được xử lý" });
    }

    // Update report status
    report.Status = "resolved";
    report.AdminNotes = request.AdminNotes;
    report.UpdatedAt = DateTime.UtcNow;

    switch (request.Action.ToLower())
    {
      case "warning":
        if (report.ReportedUserId.HasValue)
        {
          var warningNotification = new Notification
          {
            UserId = report.ReportedUserId.Value,
            Type = "violation_warning",
            Title = "Cảnh báo vi phạm",
            Message = string.IsNullOrEmpty(request.AdminNotes)
              ? $"Bài đăng '{listing.Title}' của bạn vi phạm quy định. Vui lòng chỉnh sửa."
              : $"Bài đăng '{listing.Title}' vi phạm quy định.\n\nLý do: {request.AdminNotes}\n\nVui lòng chỉnh sửa và tuân thủ quy định.",
            IsRead = false,
            CreatedAt = DateTime.UtcNow
          };
          _context.Notifications.Add(warningNotification);
        }
        break;

      case "hide_content":
        listing.Status = "hidden";
        listing.UpdatedAt = DateTime.UtcNow;

        if (report.ReportedUserId.HasValue)
        {
          var hideNotification = new Notification
          {
            UserId = report.ReportedUserId.Value,
            Type = "listing_hidden",
            Title = "Bài đăng bị ẩn",
            Message = string.IsNullOrEmpty(request.AdminNotes)
              ? $"Bài đăng '{listing.Title}' đã bị ẩn do vi phạm quy định."
              : $"Bài đăng '{listing.Title}' đã bị ẩn.\n\nLý do: {request.AdminNotes}",
            IsRead = false,
            CreatedAt = DateTime.UtcNow
          };
          _context.Notifications.Add(hideNotification);
        }
        break;
    }

    await _context.SaveChangesAsync();

    // Audit log
    await _auditService.LogAsync(
      AuditActions.ListingReportResolved,
      AuditActions.EntityTypes.ListingReport,
      report.Id,
      new { status = "pending", listingId = listing.Id, listingTitle = listing.Title },
      new { status = "resolved", action = request.Action, adminNotes = request.AdminNotes });

    _logger.LogInformation("Staff handled listing report {ReportId} with action {Action}", report.Id, request.Action);
    return Ok(new { message = $"Đã xử lý báo cáo với action: {request.Action}" });
  }

  private async Task<ActionResult> HandleUserReportAction(UserReport report, StaffReportActionRequest request)
  {
    // Prevent re-processing a report that's already resolved
    if (string.Equals(report.Status, "resolved", StringComparison.OrdinalIgnoreCase))
    {
      return BadRequest(new { message = "Báo cáo đã được xử lý" });
    }

    // Update report status
    report.Status = "resolved";
    report.AdminNotes = request.AdminNotes;
    report.UpdatedAt = DateTime.UtcNow;

    var reportedUser = await _context.Users.FindAsync(report.ReportedUserId);
    if (reportedUser == null)
      return NotFound(new { message = "Không tìm thấy người dùng bị báo cáo" });

    switch (request.Action.ToLower())
    {
      case "warning":
        var warningNotification = new Notification
        {
          UserId = report.ReportedUserId,
          Type = "violation_warning",
          Title = "Cảnh báo vi phạm",
          Message = string.IsNullOrEmpty(request.AdminNotes)
            ? "Bạn đã bị báo cáo do vi phạm quy định. Vui lòng tuân thủ quy định cộng đồng."
            : $"Bạn đã bị báo cáo do vi phạm quy định.\n\nLý do: {request.AdminNotes}\n\nVui lòng tuân thủ quy định cộng đồng.",
          IsRead = false,
          CreatedAt = DateTime.UtcNow
        };
        _context.Notifications.Add(warningNotification);

        // Log violation
        var warningViolation = new UserViolation
        {
          UserId = report.ReportedUserId,
          ViolationType = "chat",
          ReportId = report.Id,
          ActionTaken = "warning",
          CreatedAt = DateTime.UtcNow
        };
        _context.UserViolations.Add(warningViolation);
        break;

      case "ban_chat_7days":
        // Staff can only ban chat for 7 days
        var newChatBanUntil = DateTime.UtcNow.AddDays(7);
        
        // If user already has a longer ban, don't override
        if (reportedUser.ChatBanUntil.HasValue && reportedUser.ChatBanUntil.Value > newChatBanUntil)
        {
          return BadRequest(new 
          { 
            message = $"User đã bị ban chat đến {reportedUser.ChatBanUntil.Value:dd/MM/yyyy HH:mm}. Staff không thể override ban dài hơn. Vui lòng escalate to Admin." 
          });
        }

        reportedUser.ChatBanUntil = newChatBanUntil;

        var chatBanNotification = new Notification
        {
          UserId = report.ReportedUserId,
          Type = "chat_ban",
          Title = "Bị khóa nhắn tin",
          Message = $"Bạn đã bị khóa chức năng nhắn tin trong 7 ngày do vi phạm quy định.\n\nLý do: {request.AdminNotes ?? "Vi phạm quy định cộng đồng"}\n\nThời gian mở khóa: {newChatBanUntil:dd/MM/yyyy HH:mm}",
          IsRead = false,
          CreatedAt = DateTime.UtcNow
        };
        _context.Notifications.Add(chatBanNotification);

        // Log violation
        var chatBanViolation = new UserViolation
        {
          UserId = report.ReportedUserId,
          ViolationType = "chat",
          ReportId = report.Id,
          ActionTaken = "ban_chat_7days",
          CreatedAt = DateTime.UtcNow
        };
        _context.UserViolations.Add(chatBanViolation);
        break;

      case "ban_post_7days":
        // Staff can only ban post for 7 days
        var newPostBanUntil = DateTime.UtcNow.AddDays(7);
        
        // If user already has a longer ban, don't override
        if (reportedUser.PostBanUntil.HasValue && reportedUser.PostBanUntil.Value > newPostBanUntil)
        {
          return BadRequest(new 
          { 
            message = $"User đã bị ban đăng tin đến {reportedUser.PostBanUntil.Value:dd/MM/yyyy HH:mm}. Staff không thể override ban dài hơn. Vui lòng escalate to Admin." 
          });
        }

        reportedUser.PostBanUntil = newPostBanUntil;

        var postBanNotification = new Notification
        {
          UserId = report.ReportedUserId,
          Type = "post_ban",
          Title = "Bị khóa đăng tin",
          Message = $"Bạn đã bị khóa chức năng đăng tin trong 7 ngày do vi phạm quy định.\n\nLý do: {request.AdminNotes ?? "Vi phạm quy định cộng đồng"}\n\nThời gian mở khóa: {newPostBanUntil:dd/MM/yyyy HH:mm}",
          IsRead = false,
          CreatedAt = DateTime.UtcNow
        };
        _context.Notifications.Add(postBanNotification);

        // Log violation
        var postBanViolation = new UserViolation
        {
          UserId = report.ReportedUserId,
          ViolationType = "post",
          ReportId = report.Id,
          ActionTaken = "ban_post_7days",
          CreatedAt = DateTime.UtcNow
        };
        _context.UserViolations.Add(postBanViolation);
        break;

      case "hide_content":
        // For user reports (messages), we don't hide content directly
        // Just send notification
        var hideNotification = new Notification
        {
          UserId = report.ReportedUserId,
          Type = "content_warning",
          Title = "Cảnh báo nội dung",
          Message = string.IsNullOrEmpty(request.AdminNotes)
            ? "Nội dung của bạn đã bị báo cáo. Vui lòng chú ý hành vi."
            : $"Nội dung của bạn đã bị báo cáo.\n\nLý do: {request.AdminNotes}\n\nVui lòng chú ý hành vi.",
          IsRead = false,
          CreatedAt = DateTime.UtcNow
        };
        _context.Notifications.Add(hideNotification);
        break;
    }

    await _context.SaveChangesAsync();

    // Audit log
    await _auditService.LogAsync(
      AuditActions.UserReportResolved,
      AuditActions.EntityTypes.UserReport,
      report.Id,
      new { status = "pending", reportedUserId = report.ReportedUserId },
      new { status = "resolved", action = request.Action, adminNotes = request.AdminNotes });

    _logger.LogInformation("Staff handled user report {ReportId} with action {Action}", report.Id, request.Action);
    return Ok(new { message = $"Đã xử lý báo cáo với action: {request.Action}" });
  }

  // ==================== VIOLATION HISTORY (READ-ONLY) ====================

  /// <summary>
  /// Get violation history of a user (Staff read-only access)
  /// </summary>
  [HttpGet("violations/user/{userId}")]
  public async Task<ActionResult<UserViolationHistoryDto>> GetUserViolationHistory(Guid userId)
  {
    try
    {
      var user = await _context.Users.FindAsync(userId);
      if (user == null)
        return NotFound(new { message = "Không tìm thấy người dùng" });

      var violations = await _context.UserViolations
        .Where(v => v.UserId == userId)
        .OrderByDescending(v => v.CreatedAt)
        .Take(20)
        .Select(v => new ViolationItemDto
        {
          Id = v.Id,
          Type = v.ViolationType,
          Reason = v.ActionTaken,
          ActionTaken = v.ActionTaken,
          CreatedAt = v.CreatedAt,
          ExpiresAt = null // UserViolation doesn't have ExpiresAt
        })
        .ToListAsync();

      var totalViolations = await _context.UserViolations
        .Where(v => v.UserId == userId)
        .CountAsync();

      var activeViolations = await _context.UserViolations
        .Where(v => v.UserId == userId)
        .CountAsync();

      return Ok(new UserViolationHistoryDto
      {
        UserId = userId,
        UserName = user.FullName ?? "Unknown",
        TotalViolations = totalViolations,
        ActiveViolations = activeViolations,
        RecentViolations = violations
      });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting violation history for user {UserId}", userId);
      return StatusCode(500, new { message = "Lỗi khi lấy lịch sử vi phạm" });
    }
  }
}

