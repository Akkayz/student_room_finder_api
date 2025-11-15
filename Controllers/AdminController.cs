using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Authorization;
using student_room_finder_api.Data;
using student_room_finder_api.DTOs.Admin;
using student_room_finder_api.Models;
using System.Text.Json;

namespace student_room_finder_api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = PolicyNames.RequireAdminRole)]
public class AdminController : ControllerBase
{
  private readonly ApplicationDbContext _context;
  private readonly ILogger<AdminController> _logger;

  public AdminController(ApplicationDbContext context, ILogger<AdminController> logger)
  {
    _context = context;
    _logger = logger;
  }

  // ==================== USER MANAGEMENT ====================

  /// <summary>
  /// Get all users with their roles and statistics
  /// </summary>
  [HttpGet("users")]
  public async Task<ActionResult<List<UserListDto>>> GetAllUsers(
    [FromQuery] int page = 1,
    [FromQuery] int pageSize = 20,
    [FromQuery] string? search = null)
  {
    try
    {
      var query = _context.Users
        .Include(u => u.UserRoles)
          .ThenInclude(ur => ur.Role)
        .AsQueryable();

      // Search filter
      if (!string.IsNullOrWhiteSpace(search))
      {
        query = query.Where(u =>
          u.FullName!.Contains(search) ||
          u.Email!.Contains(search) ||
          u.Phone!.Contains(search));
      }

      var totalUsers = await query.CountAsync();
      var users = await query
        .OrderByDescending(u => u.CreatedAt)
        .Skip((page - 1) * pageSize)
        .Take(pageSize)
        .Select(u => new UserListDto
        {
          UserId = u.Id,
          Username = u.FullName,
          FullName = u.FullName,
          Email = u.Email,
          Phone = u.Phone,
          Picture = u.Profile != null ? u.Profile.AvatarUrl : null,
          IsLocked = u.IsLocked,
          CreatedAt = u.CreatedAt,
          Roles = u.UserRoles.Select(ur => ur.Role!.Name).ToList(),
          TotalListings = _context.Listings.Count(l => l.UserId == u.Id)
        })
        .ToListAsync();

      Response.Headers.Add("X-Total-Count", totalUsers.ToString());
      Response.Headers.Add("X-Page", page.ToString());
      Response.Headers.Add("X-Page-Size", pageSize.ToString());

      return Ok(users);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting all users");
      return StatusCode(500, new { message = "Internal server error" });
    }
  }

  /// <summary>
  /// Get user details by ID
  /// </summary>
  [HttpGet("users/{userId}")]
  public async Task<ActionResult<UserListDto>> GetUserById(Guid userId)
  {
    try
    {
      var user = await _context.Users
        .Include(u => u.UserRoles)
          .ThenInclude(ur => ur.Role)
        .Include(u => u.Profile)
        .FirstOrDefaultAsync(u => u.Id == userId);

      if (user == null)
      {
        return NotFound(new { message = "User not found" });
      }

      var userDto = new UserListDto
      {
        UserId = user.Id,
        Username = user.FullName,
        FullName = user.FullName,
        Email = user.Email,
        Phone = user.Phone,
        Picture = user.Profile?.AvatarUrl,
        IsLocked = user.IsLocked,
        CreatedAt = user.CreatedAt,
        Roles = user.UserRoles.Select(ur => ur.Role!.Name).ToList(),
        TotalListings = await _context.Listings.CountAsync(l => l.UserId == user.Id)
      };

      return Ok(userDto);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting user {UserId}", userId);
      return StatusCode(500, new { message = "Internal server error" });
    }
  }

  /// <summary>
  /// Update user roles
  /// </summary>
  [HttpPut("users/roles")]
  public async Task<ActionResult> UpdateUserRoles([FromBody] UpdateUserRolesRequest request)
  {
    try
    {
      var user = await _context.Users
        .Include(u => u.UserRoles)
        .FirstOrDefaultAsync(u => u.Id == request.UserId);

      if (user == null)
      {
        return NotFound(new { message = "User not found" });
      }

      // Remove existing roles
      _context.UserRoles.RemoveRange(user.UserRoles);

      // Add new roles
      foreach (var roleName in request.RoleNames)
      {
        var role = await _context.Roles.FirstOrDefaultAsync(r => r.Name == roleName);
        if (role != null)
        {
          user.UserRoles.Add(new UserRole
          {
            UserId = user.Id,
            RoleId = role.Id
          });
        }
      }

      await _context.SaveChangesAsync();

      _logger.LogInformation("Updated roles for user {UserId}: {Roles}", user.Id, string.Join(", ", request.RoleNames));

      return Ok(new { message = "User roles updated successfully" });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error updating user roles for user {UserId}", request.UserId);
      return StatusCode(500, new { message = "Internal server error" });
    }
  }

  /// <summary>
  /// Lock/unlock user account
  /// </summary>
  [HttpPut("users/lock")]
  public async Task<ActionResult> LockUser([FromBody] LockUserRequest request)
  {
    try
    {
      var user = await _context.Users.FindAsync(request.UserId);

      if (user == null)
      {
        return NotFound(new { message = "User not found" });
      }

      user.IsLocked = request.IsLocked;
      await _context.SaveChangesAsync();

      _logger.LogInformation("User {UserId} {Action}. Reason: {Reason}",
        user.Id,
        request.IsLocked ? "locked" : "unlocked",
        request.Reason ?? "N/A");

      return Ok(new
      {
        message = request.IsLocked ? "User locked successfully" : "User unlocked successfully"
      });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error locking/unlocking user {UserId}", request.UserId);
      return StatusCode(500, new { message = "Internal server error" });
    }
  }

  /// <summary>
  /// Delete user account
  /// </summary>
  [HttpDelete("users/{userId}")]
  public async Task<ActionResult> DeleteUser(Guid userId, [FromBody] DeleteUserRequest? request = null)
  {
    try
    {
      var user = await _context.Users
        .Include(u => u.UserRoles)
        .Include(u => u.Profile)
        .Include(u => u.UserOAuths)
        .FirstOrDefaultAsync(u => u.Id == userId);

      if (user == null)
      {
        return NotFound(new { message = "User not found" });
      }

      // Delete related data
      _context.UserRoles.RemoveRange(user.UserRoles);
      if (user.Profile != null)
      {
        _context.Profiles.Remove(user.Profile);
      }
      _context.UserOAuths.RemoveRange(user.UserOAuths);

      // Delete all user's listings
      var listings = await _context.Listings
        .Include(l => l.ListingImages)
        .Where(l => l.UserId == userId)
        .ToListAsync();

      foreach (var listing in listings)
      {
        _context.ListingImages.RemoveRange(listing.ListingImages);
        _context.Listings.Remove(listing);
      }

      // Delete user
      _context.Users.Remove(user);
      await _context.SaveChangesAsync();

      _logger.LogInformation("User {UserId} deleted. Reason: {Reason}",
        userId,
        request?.Reason ?? "N/A");

      return Ok(new { message = "User deleted successfully" });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error deleting user {UserId}", userId);
      return StatusCode(500, new { message = "Internal server error" });
    }
  }

  // ==================== CATEGORY MANAGEMENT ====================

  /// <summary>
  /// Get all categories
  /// </summary>
  [HttpGet("categories")]
  [AllowAnonymous]
  public async Task<ActionResult<List<CategoryDto>>> GetAllCategories()
  {
    try
    {
      var categories = await _context.Categories
        .OrderBy(c => c.Name)
        .Select(c => new CategoryDto
        {
          CategoryId = c.Id,
          Name = c.Name,
          Description = c.Description,
          ListingCount = _context.Listings.Count(l => l.CategoryId == c.Id)
        })
        .ToListAsync();

      return Ok(categories);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting all categories");
      return StatusCode(500, new { message = "Internal server error" });
    }
  }

  /// <summary>
  /// Create new category
  /// </summary>
  [HttpPost("categories")]
  public async Task<ActionResult> CreateCategory([FromBody] CreateCategoryRequest request)
  {
    try
    {
      var existingCategory = await _context.Categories
        .FirstOrDefaultAsync(c => c.Name == request.Name);

      if (existingCategory != null)
      {
        return BadRequest(new { message = "Category with this name already exists" });
      }

      var category = new Category
      {
        Name = request.Name,
        Description = request.Description
      };

      _context.Categories.Add(category);
      await _context.SaveChangesAsync();

      _logger.LogInformation("Created new category: {CategoryName}", category.Name);

      return Ok(new
      {
        message = "Category created successfully",
        categoryId = category.Id
      });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error creating category");
      return StatusCode(500, new { message = "Internal server error" });
    }
  }

  /// <summary>
  /// Update category
  /// </summary>
  [HttpPut("categories/{categoryId}")]
  public async Task<ActionResult> UpdateCategory(int categoryId, [FromBody] UpdateCategoryRequest request)
  {
    try
    {
      var category = await _context.Categories.FindAsync(categoryId);

      if (category == null)
      {
        return NotFound(new { message = "Category not found" });
      }

      // Check if name is taken by another category
      var existingCategory = await _context.Categories
        .FirstOrDefaultAsync(c => c.Name == request.Name && c.Id != categoryId);

      if (existingCategory != null)
      {
        return BadRequest(new { message = "Category with this name already exists" });
      }

      category.Name = request.Name;
      category.Description = request.Description;

      await _context.SaveChangesAsync();

      _logger.LogInformation("Updated category {CategoryId}: {CategoryName}", categoryId, category.Name);

      return Ok(new { message = "Category updated successfully" });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error updating category {CategoryId}", categoryId);
      return StatusCode(500, new { message = "Internal server error" });
    }
  }

  /// <summary>
  /// Delete category
  /// </summary>
  [HttpDelete("categories/{categoryId}")]
  public async Task<ActionResult> DeleteCategory(int categoryId)
  {
    try
    {
      var category = await _context.Categories.FindAsync(categoryId);

      if (category == null)
      {
        return NotFound(new { message = "Category not found" });
      }

      // Check if category has listings
      var listingCount = await _context.Listings.CountAsync(l => l.CategoryId == categoryId);
      if (listingCount > 0)
      {
        return BadRequest(new
        {
          message = $"Cannot delete category with {listingCount} existing listings. Please reassign or delete the listings first."
        });
      }

      _context.Categories.Remove(category);
      await _context.SaveChangesAsync();

      _logger.LogInformation("Deleted category {CategoryId}: {CategoryName}", categoryId, category.Name);

      return Ok(new { message = "Category deleted successfully" });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error deleting category {CategoryId}", categoryId);
      return StatusCode(500, new { message = "Internal server error" });
    }
  }

  // ==================== LISTING MANAGEMENT ====================

  /// <summary>
  /// Get all listings (with filters)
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
        query = query.Where(l => l.UserId == request.UserId.Value);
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
  /// Delete any listing (Admin only)
  /// </summary>
  [HttpDelete("listings/{listingId}")]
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

      _logger.LogInformation("Deleted listing {ListingId}. Reason: {Reason}",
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

  // ==================== LISTING REVIEW (APPROVAL) MANAGEMENT ====================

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

      // Update listing status to 'published' (changed from 'approved')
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

      _logger.LogInformation("Approved listing {ListingId} by reviewer {ReviewerId}", request.ListingId, reviewerId);

      return Ok(new ListingReviewResponse
      {
        Success = true,
        Message = "Listing approved successfully",
        NewStatus = "published" // Changed from 'approved'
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

      _logger.LogInformation("Rejected listing {ListingId} by reviewer {ReviewerId}. Reason: {Reason}",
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
  /// Ẩn bài đăng (Hide listing)
  /// </summary>
  [HttpPost("listings/hide")]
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

      _logger.LogInformation("Hidden listing {ListingId} by reviewer {ReviewerId}. Reason: {Reason}",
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

      _logger.LogInformation("Unhidden listing {ListingId} by reviewer {ReviewerId}", request.ListingId, reviewerId);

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
  /// Khôi phục bài đăng đã xóa (soft delete)
  /// </summary>
  [HttpPost("listings/restore")]
  [Authorize(Policy = PolicyNames.CanManageAllListings)]
  public async Task<ActionResult> RestoreListing([FromBody] RestoreListingRequest request)
  {
    try
    {
      var listing = await _context.Listings
        .Include(l => l.User)
        .FirstOrDefaultAsync(l => l.Id == request.ListingId && l.DeletedAt != null);

      if (listing == null)
      {
        return NotFound(new { message = "Deleted listing not found" });
      }

      // Restore listing
      listing.DeletedAt = null;
      listing.Status = "draft"; // Set to draft, user can re-submit for approval
      listing.UpdatedAt = DateTime.UtcNow;

      // Create notification for listing owner using 'system' type (allowed by constraint)
      if (listing.UserId.HasValue)
      {
        var notification = new Notification
        {
          UserId = listing.UserId.Value,
          Type = "system", // Use 'system' type as 'listing_restored' is not in allowed values
          Title = "Bài đăng đã được khôi phục",
          Message = $"Bài đăng '{listing.Title}' của bạn đã được khôi phục bởi Admin. Vui lòng kiểm tra và gửi duyệt lại nếu cần.",
          RelatedType = "listing",
          RelatedId = listing.Id,
          ActionUrl = $"/my-listings",
          IsRead = false,
          CreatedAt = DateTime.UtcNow
        };

        _context.Notifications.Add(notification);
      }

      await _context.SaveChangesAsync();

      _logger.LogInformation("Restored listing {ListingId}", request.ListingId);

      return Ok(new { success = true, message = "Listing restored successfully" });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error restoring listing {ListingId}", request.ListingId);
      return StatusCode(500, new { message = "Internal server error" });
    }
  }

  /// <summary>
  /// Get listing detail for Admin/Staff (includes deleted listings)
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
  /// Lấy lịch sử duyệt bài của một listing
  /// </summary>
  [HttpGet("listings/{listingId}/reviews")]
  [Authorize(Policy = PolicyNames.CanViewAllListings)]
  public async Task<ActionResult<GetListingReviewHistoryResponse>> GetListingReviewHistory(Guid listingId)
  {
    try
    {
      var reviews = await _context.ListingReviews
        .Where(lr => lr.ListingId == listingId)
        .Include(lr => lr.Reviewer)
        .Include(lr => lr.Listing)
        .OrderByDescending(lr => lr.CreatedAt)
        .Select(lr => new ListingReviewDto
        {
          Id = lr.Id,
          ListingId = lr.ListingId,
          ListingTitle = lr.Listing!.Title,
          ReviewerId = lr.ReviewerId,
          ReviewerName = lr.Reviewer != null ? lr.Reviewer.FullName : "System",
          Action = lr.Action,
          Reason = lr.Reason,
          CreatedAt = lr.CreatedAt
        })
        .ToListAsync();

      return Ok(new GetListingReviewHistoryResponse
      {
        Reviews = reviews,
        TotalCount = reviews.Count
      });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting review history for listing {ListingId}", listingId);
      return StatusCode(500, new { message = "Internal server error" });
    }
  }

  // ==================== USER REPORTS MANAGEMENT ====================

  /// <summary>
  /// Get all user reports with filters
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
      // We'll combine UserReports and ListingReports into a single unified response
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
          // Disable listing query
          listingQuery = listingQuery.Where(r => false);
        }
        else if (source == "listing")
        {
          // Disable user query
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
          // Map listing id/title into the conversation fields so admin UI can reuse the same view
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

      // Combine, order and paginate in-memory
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
          // Listing reports/images removed — Images not included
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
  /// Get report details by ID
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
          // Images not included for user reports/listing reports in unified DTO
          Status = userReport.Status,
          AdminNotes = userReport.AdminNotes,
          CreatedAt = userReport.CreatedAt,
          UpdatedAt = userReport.UpdatedAt
        };

        return Ok(reportDto);
      }

      // Not a user report — try listing reports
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
        // Images not included for listing reports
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
  /// Update report status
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
      // Try update on user reports first
      var userReport = await _context.UserReports.FirstOrDefaultAsync(r => r.Id == reportId);
      if (userReport != null)
      {
        userReport.Status = request.Status.ToLower();
        userReport.AdminNotes = request.AdminNotes?.Trim();
        userReport.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        _logger.LogInformation("UserReport {ReportId} status updated to {Status}", reportId, request.Status);
        return Ok(new { message = "Cập nhật trạng thái thành công" });
      }

      // Try listing reports
      var listingReport = await _context.ListingReports.FirstOrDefaultAsync(r => r.Id == reportId);
      if (listingReport != null)
      {
        listingReport.Status = request.Status.ToLower();
        listingReport.AdminNotes = request.AdminNotes?.Trim();
        listingReport.UpdatedAt = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        _logger.LogInformation("ListingReport {ReportId} status updated to {Status}", reportId, request.Status);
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
}

