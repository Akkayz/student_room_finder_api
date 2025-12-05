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

  // ==================== VIP MANAGEMENT (Staff accessible) ====================

  /// <summary>
  /// Get all VIP packages (Staff can view)
  /// </summary>
  [HttpGet("vip-packages")]
  public async Task<ActionResult<List<VipPackageListDto>>> GetVipPackages()
  {
    try
    {
      var packages = await _context.VipPackages
        .OrderBy(p => p.PriorityLevel)
        .Select(p => new VipPackageListDto
        {
          Id = p.Id,
          Name = p.Name,
          Description = p.Description,
          Price = p.Price,
          DurationDays = p.DurationDays,
          MaxListings = p.MaxListings,
          PriorityLevel = p.PriorityLevel,
          SkipReview = p.SkipReview,
          Badge = p.Badge,
          IsActive = p.IsActive,
          CreatedAt = p.CreatedAt,
          ActiveSubscriptions = _context.UserSubscriptions
            .Count(s => s.PackageId == p.Id && s.Status == "active" && s.EndDate > DateTime.UtcNow)
        })
        .ToListAsync();

      return Ok(packages);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting VIP packages");
      return StatusCode(500, new { message = "Lỗi khi lấy danh sách gói VIP" });
    }
  }

  /// <summary>
  /// Get all VIP subscriptions (Staff can view)
  /// </summary>
  [HttpGet("vip-subscriptions")]
  public async Task<ActionResult<object>> GetVipSubscriptions(
    [FromQuery] int page = 1,
    [FromQuery] int pageSize = 20,
    [FromQuery] string? status = null,
    [FromQuery] string? search = null)
  {
    try
    {
      var query = _context.UserSubscriptions
        .Include(s => s.User)
          .ThenInclude(u => u.Profile)
        .Include(s => s.Package)
        .AsQueryable();

      if (!string.IsNullOrEmpty(status))
      {
        if (status == "active")
          query = query.Where(s => s.Status == "active" && s.EndDate > DateTime.UtcNow);
        else if (status == "expired")
          query = query.Where(s => s.Status == "expired" || s.EndDate <= DateTime.UtcNow);
        else
          query = query.Where(s => s.Status == status);
      }

      if (!string.IsNullOrWhiteSpace(search))
      {
        query = query.Where(s =>
          s.User.FullName!.Contains(search) ||
          s.User.Email!.Contains(search));
      }

      var totalCount = await query.CountAsync();
      var subscriptions = await query
        .OrderByDescending(s => s.CreatedAt)
        .Skip((page - 1) * pageSize)
        .Take(pageSize)
        .Select(s => new VipSubscriptionListDto
        {
          Id = s.Id,
          UserId = s.UserId,
          UserFullName = s.User.FullName,
          UserEmail = s.User.Email,
          UserAvatar = s.User.Profile != null ? s.User.Profile.AvatarUrl : null,
          PackageId = s.PackageId,
          PackageName = s.Package.Name,
          Badge = s.Package.Badge,
          StartDate = s.StartDate,
          EndDate = s.EndDate,
          Status = s.EndDate > DateTime.UtcNow ? s.Status : "expired",
          CreatedAt = s.CreatedAt,
          DaysRemaining = s.EndDate > DateTime.UtcNow 
            ? (int)(s.EndDate - DateTime.UtcNow).TotalDays 
            : 0
        })
        .ToListAsync();

      return Ok(new
      {
        subscriptions,
        totalCount,
        page,
        pageSize,
        totalPages = (int)Math.Ceiling((double)totalCount / pageSize)
      });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting VIP subscriptions");
      return StatusCode(500, new { message = "Lỗi khi lấy danh sách đăng ký VIP" });
    }
  }

  /// <summary>
  /// Grant VIP to user (Staff can grant VIP)
  /// </summary>
  [HttpPost("vip-subscriptions/grant")]
  public async Task<ActionResult> GrantVipToUser([FromBody] GrantVipRequest request)
  {
    try
    {
      var staffId = Guid.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value!);

      var user = await _context.Users.FindAsync(request.UserId);
      if (user == null)
        return NotFound(new { message = "Không tìm thấy người dùng" });

      var package = await _context.VipPackages.FindAsync(request.PackageId);
      if (package == null)
        return NotFound(new { message = "Không tìm thấy gói VIP" });

      // Cancel existing active subscription if any
      var existingSubscription = await _context.UserSubscriptions
        .FirstOrDefaultAsync(s => s.UserId == request.UserId && s.Status == "active" && s.EndDate > DateTime.UtcNow);

      if (existingSubscription != null)
      {
        existingSubscription.Status = "cancelled";
        existingSubscription.EndDate = DateTime.UtcNow;
      }

      // Create new subscription
      var durationDays = request.CustomDurationDays ?? package.DurationDays;
      var subscription = new UserSubscription
      {
        UserId = request.UserId,
        PackageId = request.PackageId,
        StartDate = DateTime.UtcNow,
        EndDate = DateTime.UtcNow.AddDays(durationDays),
        Status = "active"
      };

      _context.UserSubscriptions.Add(subscription);

      // Create audit log
      var wallet = await _context.Wallets.FirstOrDefaultAsync(w => w.UserId == request.UserId);
      if (wallet != null)
      {
        var auditLog = new WalletAuditLog
        {
          WalletId = wallet.Id,
          AdminId = staffId,
          Action = "grant_vip",
          Amount = 0,
          BalanceBefore = wallet.Balance,
          BalanceAfter = wallet.Balance,
          Reason = request.Reason ?? $"[Staff] Cấp VIP {package.Name} ({durationDays} ngày)",
          RelatedId = subscription.Id
        };
        _context.WalletAuditLogs.Add(auditLog);
      }

      await _context.SaveChangesAsync();

      _logger.LogInformation("Staff {StaffId} granted VIP package {PackageId} to user {UserId}",
        staffId, request.PackageId, request.UserId);

      return Ok(new { message = $"Đã cấp VIP {package.Name} cho người dùng thành công" });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error granting VIP to user");
      return StatusCode(500, new { message = "Lỗi khi cấp VIP cho người dùng" });
    }
  }

  /// <summary>
  /// Get wallet details for a user (Staff can view)
  /// </summary>
  [HttpGet("wallets/{userId}")]
  public async Task<ActionResult<WalletListDto>> GetUserWallet(Guid userId)
  {
    try
    {
      var wallet = await _context.Wallets
        .Include(w => w.User)
          .ThenInclude(u => u.Profile)
        .FirstOrDefaultAsync(w => w.UserId == userId);

      if (wallet == null)
        return NotFound(new { message = "Không tìm thấy ví của người dùng" });

      var result = new WalletListDto
      {
        Id = wallet.Id,
        UserId = wallet.UserId,
        UserFullName = wallet.User.FullName,
        UserEmail = wallet.User.Email,
        UserAvatar = wallet.User.Profile?.AvatarUrl,
        Balance = wallet.Balance,
        CreatedAt = wallet.CreatedAt,
        UpdatedAt = wallet.UpdatedAt,
        TotalTransactions = await _context.Transactions.CountAsync(t => t.WalletId == wallet.Id),
        TotalDeposited = await _context.Transactions
          .Where(t => t.WalletId == wallet.Id && t.Type == "deposit" && t.Status == "completed")
          .SumAsync(t => t.Amount),
        TotalSpent = await _context.Transactions
          .Where(t => t.WalletId == wallet.Id && t.Type == "purchase" && t.Status == "completed")
          .SumAsync(t => Math.Abs(t.Amount)),
        IsVip = await _context.UserSubscriptions
          .AnyAsync(s => s.UserId == userId && s.Status == "active" && s.EndDate > DateTime.UtcNow),
        VipBadge = await _context.UserSubscriptions
          .Where(s => s.UserId == userId && s.Status == "active" && s.EndDate > DateTime.UtcNow)
          .Select(s => s.Package.Badge)
          .FirstOrDefaultAsync()
      };

      return Ok(result);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting wallet for user {UserId}", userId);
      return StatusCode(500, new { message = "Lỗi khi lấy thông tin ví" });
    }
  }

  /// <summary>
  /// Search users for VIP grant (Staff helper)
  /// </summary>
  [HttpGet("users/search")]
  public async Task<ActionResult<object>> SearchUsersForVip([FromQuery] string query)
  {
    try
    {
      if (string.IsNullOrWhiteSpace(query) || query.Length < 2)
        return Ok(new { users = new List<object>() });

      var lowerQuery = query.ToLower();
      
      // Search all users (not just role "User") - admin can grant VIP to anyone
      var users = await _context.Users
        .Include(u => u.Profile)
        .Where(u => 
          (u.FullName != null && u.FullName.ToLower().Contains(lowerQuery)) || 
          (u.Email != null && u.Email.ToLower().Contains(lowerQuery)) ||
          (u.Phone != null && u.Phone.Contains(query)))
        .Take(15)
        .Select(u => new
        {
          id = u.Id,
          fullName = u.FullName,
          email = u.Email,
          phone = u.Phone,
          avatar = u.Profile != null ? u.Profile.AvatarUrl : null,
          isVip = _context.UserSubscriptions
            .Any(s => s.UserId == u.Id && s.Status == "active" && s.EndDate > DateTime.UtcNow),
          vipBadge = _context.UserSubscriptions
            .Where(s => s.UserId == u.Id && s.Status == "active" && s.EndDate > DateTime.UtcNow)
            .Select(s => s.Package.Badge)
            .FirstOrDefault()
        })
        .ToListAsync();

      return Ok(new { users });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error searching users");
      return StatusCode(500, new { message = "Lỗi khi tìm kiếm người dùng" });
    }
  }
}
