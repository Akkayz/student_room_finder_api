using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Authorization;
using student_room_finder_api.Data;
using student_room_finder_api.DTOs.Admin;
using student_room_finder_api.Models;
using student_room_finder_api.Services;
using System.Text.Json;

namespace student_room_finder_api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AdminController : ControllerBase
{
  private readonly ApplicationDbContext _context;
  private readonly ILogger<AdminController> _logger;
  private readonly IAuditService _auditService;

  public AdminController(
    ApplicationDbContext context, 
    ILogger<AdminController> logger,
    IAuditService auditService)
  {
    _context = context;
    _logger = logger;
    _auditService = auditService;
  }

  // ==================== USER MANAGEMENT ====================

  /// <summary>
  /// Get all users with their roles and statistics
  /// </summary>
  [HttpGet("users")]
  [Authorize(Policy = PolicyNames.RequireAdminRole)]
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
          ChatBanUntil = u.ChatBanUntil,
          PostBanUntil = u.PostBanUntil,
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
  [Authorize(Policy = PolicyNames.CanManageRoles)]
  public async Task<ActionResult> UpdateUserRoles([FromBody] UpdateUserRolesRequest request)
  {
    try
    {
      var user = await _context.Users
        .Include(u => u.UserRoles)
          .ThenInclude(ur => ur.Role)
        .FirstOrDefaultAsync(u => u.Id == request.UserId);

      if (user == null)
      {
        return NotFound(new { message = "User not found" });
      }

      // Capture old roles for audit log
      var oldRoles = user.UserRoles.Select(ur => ur.Role!.Name).ToList();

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

      // Audit log for role change
      await _auditService.LogAsync(
        AuditActions.UserRoleChanged,
        AuditActions.EntityTypes.User,
        user.Id,
        new { roles = oldRoles },
        new { roles = request.RoleNames });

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
  [Authorize(Policy = PolicyNames.CanManageUsers)]
  public async Task<ActionResult> LockUser([FromBody] LockUserRequest request)
  {
    try
    {
      var user = await _context.Users.FindAsync(request.UserId);

      if (user == null)
      {
        return NotFound(new { message = "User not found" });
      }

      var wasLocked = user.IsLocked;
      user.IsLocked = request.IsLocked;
      await _context.SaveChangesAsync();

      // Audit log for lock/unlock
      await _auditService.LogAsync(
        request.IsLocked ? AuditActions.UserLocked : AuditActions.UserUnlocked,
        AuditActions.EntityTypes.User,
        user.Id,
        new { isLocked = wasLocked },
        new { isLocked = request.IsLocked, reason = request.Reason });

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
  /// Unban user (remove chat ban or post ban)
  /// </summary>
  [HttpPost("users/unban")]
  [Authorize(Policy = PolicyNames.CanManageUsers)]
  public async Task<ActionResult> UnbanUser([FromBody] UnbanUserRequest request)
  {
    try
    {
      var user = await _context.Users.FindAsync(request.UserId);

      if (user == null)
      {
        return NotFound(new { message = "User not found" });
      }

      // Capture old ban values for audit
      var oldChatBan = user.ChatBanUntil;
      var oldPostBan = user.PostBanUntil;
      var unbanned = false;

      if (request.BanType == "chat" || request.BanType == "both")
      {
        if (user.ChatBanUntil.HasValue)
        {
          user.ChatBanUntil = null;
          unbanned = true;
          _logger.LogInformation("Removed chat ban for user {UserId}", user.Id);
        }
      }

      if (request.BanType == "post" || request.BanType == "both")
      {
        if (user.PostBanUntil.HasValue)
        {
          user.PostBanUntil = null;
          unbanned = true;
          _logger.LogInformation("Removed post ban for user {UserId}", user.Id);
        }
      }

      if (!unbanned)
      {
        return BadRequest(new { message = "User is not banned" });
      }

      await _context.SaveChangesAsync();

      // Audit log for unban
      await _auditService.LogAsync(
        AuditActions.UserUnbanned,
        AuditActions.EntityTypes.User,
        user.Id,
        new { chatBanUntil = oldChatBan, postBanUntil = oldPostBan, banType = request.BanType },
        new { chatBanUntil = user.ChatBanUntil, postBanUntil = user.PostBanUntil });

      // Send notification to user
      var notification = new Notification
      {
        UserId = user.Id,
        Type = "system",
        Title = "Gỡ khóa tài khoản",
        Message = request.BanType == "chat" 
          ? "Tài khoản của bạn đã được gỡ khóa chức năng nhắn tin."
          : request.BanType == "post"
          ? "Tài khoản của bạn đã được gỡ khóa chức năng đăng tin."
          : "Tài khoản của bạn đã được gỡ toàn bộ khóa.",
        IsRead = false,
        CreatedAt = DateTime.UtcNow
      };
      _context.Notifications.Add(notification);
      await _context.SaveChangesAsync();

      return Ok(new { message = "User unbanned successfully" });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error unbanning user {UserId}", request.UserId);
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

      // Capture user info for audit before deletion
      var userInfoForAudit = new
      {
        userId = user.Id,
        fullName = user.FullName,
        email = user.Email,
        phone = user.Phone,
        reason = request?.Reason
      };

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

      // Audit log for user deletion
      await _auditService.LogAsync(
        AuditActions.UserDeleted,
        AuditActions.EntityTypes.User,
        userId,
        userInfoForAudit,
        null);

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
  [Authorize(Policy = PolicyNames.CanManageCategories)]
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
  [Authorize(Policy = PolicyNames.CanManageCategories)]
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
  [Authorize(Policy = PolicyNames.CanManageCategories)]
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
  /// Delete any listing (Admin only)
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
          ActionUrl = $"/listings/{listing.Id}",
          IsRead = false,
          CreatedAt = DateTime.UtcNow
        };

        _context.Notifications.Add(notification);
      }

      // Create notification for ALL users about the new listing (except the listing owner)
      var allUsers = await _context.Users
        .Where(u => u.Id != listing.UserId && !u.IsLocked)
        .Select(u => u.Id)
        .ToListAsync();

      var newListingNotifications = allUsers.Select(userId => new Notification
      {
        UserId = userId,
        Type = "new_listing",
        Title = "Có bài đăng mới",
        Message = $"Phòng trọ mới: {listing.Title}",
        RelatedType = "listing",
        RelatedId = listing.Id,
        ActionUrl = $"/listings/{listing.Id}",
        IsRead = false,
        CreatedAt = DateTime.UtcNow
      }).ToList();

      _context.Notifications.AddRange(newListingNotifications);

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
          ActionUrl = $"/listings/{listing.Id}",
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
          ActionUrl = $"/listings/{listing.Id}",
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
          ActionUrl = $"/listings/{listing.Id}",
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
          ActionUrl = $"/listings/{listing.Id}",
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
  [Authorize(Policy = PolicyNames.RequireStaffOrAdminRole)]
  public async Task<ActionResult<GetReportsResponse>> GetAllReports(
    [FromQuery] int page = 1,
    [FromQuery] int pageSize = 20,
    [FromQuery] string? status = null,
    [FromQuery] string? reasonType = null,
    [FromQuery] string? source = null, // source: "user" | "listing" | null
    [FromQuery] string? severity = null) // Filter by escalation severity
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

      // Filter by escalation severity
      if (!string.IsNullOrWhiteSpace(severity))
      {
        userQuery = userQuery.Where(r => r.EscalationSeverity == severity);
        listingQuery = listingQuery.Where(r => r.EscalationSeverity == severity);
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
  [Authorize(Policy = PolicyNames.RequireStaffOrAdminRole)]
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
  [Authorize(Policy = PolicyNames.RequireStaffOrAdminRole)]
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

  // ==================== VIOLATION MANAGEMENT (MVP) ====================

  /// <summary>
  /// Resolve a listing report with admin action
  /// </summary>
  [HttpPost("listing-reports/{reportId}/resolve")]
  [Authorize(Policy = PolicyNames.RequireStaffOrAdminRole)]
  public async Task<ActionResult> ResolveListingReport(Guid reportId, [FromBody] ResolveReportRequest request)
  {
    try
    {
      var report = await _context.ListingReports
        .Include(r => r.Listing)
        .Include(r => r.ReportedUser)
        .FirstOrDefaultAsync(r => r.Id == reportId);

      if (report == null)
        return NotFound(new { message = "Không tìm thấy báo cáo" });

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

      // Handle action
      switch (request.Action.ToLower())
      {
        case "warning":
          // Gửi cảnh báo cho user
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
              RelatedType = "listing",
              RelatedId = listing.Id,
              ActionUrl = $"/listings/{listing.Id}",
              IsRead = false,
              CreatedAt = DateTime.UtcNow
            };
            _context.Notifications.Add(warningNotification);

            // Log violation
            var violation = new UserViolation
            {
              UserId = report.ReportedUserId.Value,
              ViolationType = "listing",
              ReportId = reportId,
              ActionTaken = "warning",
              CreatedAt = DateTime.UtcNow
            };
            _context.UserViolations.Add(violation);
          }
          break;

        case "hide_listing":
          // Ẩn bài đăng
          listing.Status = "hidden";
          listing.HiddenReason = request.AdminNotes ?? "Vi phạm quy định";

          if (report.ReportedUserId.HasValue)
          {
            var notification = new Notification
            {
              UserId = report.ReportedUserId.Value,
              Type = "listing_violated",
              Title = "Bài đăng bị ẩn",
              Message = string.IsNullOrEmpty(request.AdminNotes)
                ? $"Bài đăng '{listing.Title}' đã bị ẩn vì vi phạm quy định. Vui lòng chỉnh sửa và gửi duyệt lại."
                : $"Bài đăng '{listing.Title}' đã bị ẩn vì vi phạm quy định.\n\nLý do: {request.AdminNotes}\n\nVui lòng chỉnh sửa và gửi duyệt lại.",
              RelatedType = "listing",
              RelatedId = listing.Id,
              ActionUrl = $"/listings/{listing.Id}",
              IsRead = false,
              CreatedAt = DateTime.UtcNow
            };
            _context.Notifications.Add(notification);

            // Log violation
            var violation = new UserViolation
            {
              UserId = report.ReportedUserId.Value,
              ViolationType = "listing",
              ReportId = reportId,
              ActionTaken = "hide_listing",
              CreatedAt = DateTime.UtcNow
            };
            _context.UserViolations.Add(violation);
          }
          break;

        default:
          return BadRequest(new { message = "Hành động không hợp lệ. Sử dụng: warning, hide_listing" });
      }

      await _context.SaveChangesAsync();

      // Audit log for listing report resolution
      await _auditService.LogAsync(
        AuditActions.ListingReportResolved,
        AuditActions.EntityTypes.ListingReport,
        reportId,
        new { status = "pending", listingId = listing.Id, listingTitle = listing.Title },
        new { status = "resolved", action = request.Action, adminNotes = request.AdminNotes });

      return Ok(new { message = "Đã xử lý báo cáo thành công", action = request.Action });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error resolving listing report {ReportId}", reportId);
      return StatusCode(500, new { message = "Lỗi khi xử lý báo cáo" });
    }
  }

  /// <summary>
  /// Resolve a user/chat report with admin action
  /// </summary>
  [HttpPost("user-reports/{reportId}/resolve")]
  [Authorize(Policy = PolicyNames.RequireStaffOrAdminRole)]
  public async Task<ActionResult> ResolveUserReport(Guid reportId, [FromBody] ResolveReportRequest request)
  {
    try
    {
      var report = await _context.UserReports
        .Include(r => r.ReportedUser)
        .FirstOrDefaultAsync(r => r.Id == reportId);

      if (report == null)
        return NotFound(new { message = "Không tìm thấy báo cáo" });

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

      // Handle action
      switch (request.Action.ToLower())
      {
        case "warning":
          // Gửi cảnh báo
          var warningNotification = new Notification
          {
            UserId = report.ReportedUserId,
            Type = "violation_warning",
            Title = "Cảnh báo vi phạm",
            Message = "Tin nhắn của bạn bị báo cáo vi phạm. Vui lòng tuân thủ quy định.",
            RelatedType = "conversation",
            RelatedId = report.ConversationId,
            IsRead = false,
            CreatedAt = DateTime.UtcNow
          };
          _context.Notifications.Add(warningNotification);

          // Log violation
          var warningViolation = new UserViolation
          {
            UserId = report.ReportedUserId,
            ViolationType = "chat",
            ReportId = reportId,
            ActionTaken = "warning",
            CreatedAt = DateTime.UtcNow
          };
          _context.UserViolations.Add(warningViolation);
          break;

        case "ban_chat":
          // Khóa chat 24 giờ (MVP - cố định)
          reportedUser.ChatBanUntil = DateTime.UtcNow.AddHours(24);

          var banNotification = new Notification
          {
            UserId = report.ReportedUserId,
            Type = "chat_ban",
            Title = "Bị khóa nhắn tin",
            Message = "Bạn đã bị khóa chức năng nhắn tin trong 24 giờ do vi phạm quy định.",
            IsRead = false,
            CreatedAt = DateTime.UtcNow
          };
          _context.Notifications.Add(banNotification);

          // Log violation
          var banViolation = new UserViolation
          {
            UserId = report.ReportedUserId,
            ViolationType = "chat",
            ReportId = reportId,
            ActionTaken = "ban_chat_24h",
            CreatedAt = DateTime.UtcNow
          };
          _context.UserViolations.Add(banViolation);
          break;

        default:
          return BadRequest(new { message = "Hành động không hợp lệ. Sử dụng: warning, ban_chat" });
      }

      await _context.SaveChangesAsync();

      // Audit log for user report resolution
      await _auditService.LogAsync(
        AuditActions.UserReportResolved,
        AuditActions.EntityTypes.UserReport,
        reportId,
        new { status = "pending", reportedUserId = report.ReportedUserId, reportedUserName = reportedUser.FullName },
        new { status = "resolved", action = request.Action, adminNotes = request.AdminNotes });

      return Ok(new { message = "Đã xử lý báo cáo thành công", action = request.Action });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error resolving user report {ReportId}", reportId);
      return StatusCode(500, new { message = "Lỗi khi xử lý báo cáo" });
    }
  }

  /// <summary>
  /// Get violation history of a user
  /// </summary>
  [HttpGet("violations/user/{userId}")]
  [Authorize(Policy = PolicyNames.RequireStaffOrAdminRole)]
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
        .ToListAsync();

      var result = new UserViolationHistoryDto
      {
        UserId = userId,
        UserName = user.FullName,
        FullName = user.FullName,
        TotalViolations = violations.Count,
        ActiveViolations = violations.Count, // AdminController doesn't filter by expiry
        ListingViolations = violations.Count(v => v.ViolationType == "listing"),
        ChatViolations = violations.Count(v => v.ViolationType == "chat"),
        ChatBanUntil = user.ChatBanUntil,
        PostBanUntil = user.PostBanUntil,
        RecentViolations = violations.Select(v => new ViolationItemDto
        {
          Id = v.Id,
          Type = v.ViolationType,
          Reason = v.ActionTaken,
          ActionTaken = v.ActionTaken,
          CreatedAt = v.CreatedAt,
          ExpiresAt = null
        }).ToList()
      };

      return Ok(result);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting violation history for user {UserId}", userId);
      return StatusCode(500, new { message = "Lỗi khi lấy lịch sử vi phạm" });
    }
  }

  // ==================== VIP PACKAGE MANAGEMENT ====================

  /// <summary>
  /// Get all VIP packages
  /// </summary>
  [HttpGet("vip-packages")]
  [Authorize(Policy = PolicyNames.RequireAdminRole)]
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
  /// Create new VIP package (Admin only)
  /// </summary>
  [HttpPost("vip-packages")]
  [Authorize(Policy = PolicyNames.RequireAdminRole)]
  public async Task<ActionResult<VipPackageListDto>> CreateVipPackage([FromBody] CreateVipPackageRequest request)
  {
    try
    {
      var package = new VipPackage
      {
        Name = request.Name,
        Description = request.Description,
        Price = request.Price,
        DurationDays = request.DurationDays,
        MaxListings = request.MaxListings,
        PriorityLevel = request.PriorityLevel,
        SkipReview = request.SkipReview,
        Badge = request.Badge,
        IsActive = request.IsActive
      };

      _context.VipPackages.Add(package);
      await _context.SaveChangesAsync();

      return Ok(new VipPackageListDto
      {
        Id = package.Id,
        Name = package.Name,
        Description = package.Description,
        Price = package.Price,
        DurationDays = package.DurationDays,
        MaxListings = package.MaxListings,
        PriorityLevel = package.PriorityLevel,
        SkipReview = package.SkipReview,
        Badge = package.Badge,
        IsActive = package.IsActive,
        CreatedAt = package.CreatedAt,
        ActiveSubscriptions = 0
      });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error creating VIP package");
      return StatusCode(500, new { message = "Lỗi khi tạo gói VIP" });
    }
  }

  /// <summary>
  /// Update VIP package (Admin only)
  /// </summary>
  [HttpPut("vip-packages/{id}")]
  [Authorize(Policy = PolicyNames.RequireAdminRole)]
  public async Task<ActionResult> UpdateVipPackage(Guid id, [FromBody] UpdateVipPackageRequest request)
  {
    try
    {
      var package = await _context.VipPackages.FindAsync(id);
      if (package == null)
        return NotFound(new { message = "Không tìm thấy gói VIP" });

      if (request.Name != null) package.Name = request.Name;
      if (request.Description != null) package.Description = request.Description;
      if (request.Price.HasValue) package.Price = request.Price.Value;
      if (request.DurationDays.HasValue) package.DurationDays = request.DurationDays.Value;
      if (request.MaxListings.HasValue) package.MaxListings = request.MaxListings.Value;
      if (request.PriorityLevel.HasValue) package.PriorityLevel = request.PriorityLevel.Value;
      if (request.SkipReview.HasValue) package.SkipReview = request.SkipReview.Value;
      if (request.Badge != null) package.Badge = request.Badge;
      if (request.IsActive.HasValue) package.IsActive = request.IsActive.Value;

      await _context.SaveChangesAsync();
      return Ok(new { message = "Cập nhật gói VIP thành công" });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error updating VIP package {PackageId}", id);
      return StatusCode(500, new { message = "Lỗi khi cập nhật gói VIP" });
    }
  }

  /// <summary>
  /// Delete VIP package (Admin only)
  /// </summary>
  [HttpDelete("vip-packages/{id}")]
  [Authorize(Policy = PolicyNames.RequireAdminRole)]
  public async Task<ActionResult> DeleteVipPackage(Guid id)
  {
    try
    {
      var package = await _context.VipPackages.FindAsync(id);
      if (package == null)
        return NotFound(new { message = "Không tìm thấy gói VIP" });

      // Check if there are active subscriptions
      var hasActiveSubscriptions = await _context.UserSubscriptions
        .AnyAsync(s => s.PackageId == id && s.Status == "active" && s.EndDate > DateTime.UtcNow);

      if (hasActiveSubscriptions)
        return BadRequest(new { message = "Không thể xóa gói VIP đang có người sử dụng. Hãy tắt trạng thái hoạt động thay vì xóa." });

      _context.VipPackages.Remove(package);
      await _context.SaveChangesAsync();

      return Ok(new { message = "Xóa gói VIP thành công" });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error deleting VIP package {PackageId}", id);
      return StatusCode(500, new { message = "Lỗi khi xóa gói VIP" });
    }
  }

  // ==================== VIP SUBSCRIPTION MANAGEMENT ====================

  /// <summary>
  /// Get all VIP subscriptions
  /// </summary>
  [HttpGet("vip-subscriptions")]
  [Authorize(Policy = PolicyNames.RequireAdminRole)]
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
  /// Grant VIP to user (Admin + Staff)
  /// </summary>
  [HttpPost("vip-subscriptions/grant")]
  [Authorize(Policy = PolicyNames.RequireAdminRole)]
  public async Task<ActionResult> GrantVipToUser([FromBody] GrantVipRequest request)
  {
    try
    {
      var adminId = Guid.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value!);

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
          AdminId = adminId,
          Action = "grant_vip",
          Amount = 0,
          BalanceBefore = wallet.Balance,
          BalanceAfter = wallet.Balance,
          Reason = request.Reason ?? $"Cấp VIP {package.Name} ({durationDays} ngày)",
          RelatedId = subscription.Id
        };
        _context.WalletAuditLogs.Add(auditLog);
      }

      await _context.SaveChangesAsync();

      // Audit log for VIP grant
      await _auditService.LogAsync(
        AuditActions.VipGranted,
        AuditActions.EntityTypes.UserSubscription,
        subscription.Id,
        null,
        new { userId = request.UserId, packageName = package.Name, durationDays, reason = request.Reason });

      return Ok(new { message = $"Đã cấp VIP {package.Name} cho người dùng thành công" });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error granting VIP to user");
      return StatusCode(500, new { message = "Lỗi khi cấp VIP cho người dùng" });
    }
  }

  /// <summary>
  /// Revoke VIP from user (Admin only)
  /// </summary>
  [HttpDelete("vip-subscriptions/{id}")]
  [Authorize(Policy = PolicyNames.RequireAdminRole)]
  public async Task<ActionResult> RevokeVip(Guid id, [FromBody] ExtendVipRequest? request)
  {
    try
    {
      var adminId = Guid.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value!);

      var subscription = await _context.UserSubscriptions
        .Include(s => s.User)
        .Include(s => s.Package)
        .FirstOrDefaultAsync(s => s.Id == id);

      if (subscription == null)
        return NotFound(new { message = "Không tìm thấy đăng ký VIP" });

      // Capture old values for audit
      var oldValues = new { status = subscription.Status, endDate = subscription.EndDate, packageName = subscription.Package?.Name };

      subscription.Status = "cancelled";
      subscription.EndDate = DateTime.UtcNow;

      // Create audit log
      var wallet = await _context.Wallets.FirstOrDefaultAsync(w => w.UserId == subscription.UserId);
      if (wallet != null)
      {
        var auditLog = new WalletAuditLog
        {
          WalletId = wallet.Id,
          AdminId = adminId,
          Action = "revoke_vip",
          Amount = 0,
          BalanceBefore = wallet.Balance,
          BalanceAfter = wallet.Balance,
          Reason = request?.Reason ?? "Thu hồi VIP",
          RelatedId = subscription.Id
        };
        _context.WalletAuditLogs.Add(auditLog);
      }

      await _context.SaveChangesAsync();

      // Audit log for VIP revoke
      await _auditService.LogAsync(
        AuditActions.VipRevoked,
        AuditActions.EntityTypes.UserSubscription,
        subscription.Id,
        oldValues,
        new { status = "cancelled", reason = request?.Reason });

      return Ok(new { message = "Đã thu hồi VIP thành công" });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error revoking VIP subscription {SubscriptionId}", id);
      return StatusCode(500, new { message = "Lỗi khi thu hồi VIP" });
    }
  }

  /// <summary>
  /// Extend VIP subscription (Admin only)
  /// </summary>
  [HttpPost("vip-subscriptions/{id}/extend")]
  [Authorize(Policy = PolicyNames.RequireAdminRole)]
  public async Task<ActionResult> ExtendVipSubscription(Guid id, [FromBody] ExtendVipRequest request)
  {
    try
    {
      var adminId = Guid.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value!);

      var subscription = await _context.UserSubscriptions
        .Include(s => s.Package)
        .FirstOrDefaultAsync(s => s.Id == id);

      if (subscription == null)
        return NotFound(new { message = "Không tìm thấy đăng ký VIP" });

      var oldEndDate = subscription.EndDate;
      var oldStatus = subscription.Status;
      subscription.EndDate = subscription.EndDate.AddDays(request.AdditionalDays);
      if (subscription.Status == "expired")
        subscription.Status = "active";

      // Create audit log
      var wallet = await _context.Wallets.FirstOrDefaultAsync(w => w.UserId == subscription.UserId);
      if (wallet != null)
      {
        var auditLog = new WalletAuditLog
        {
          WalletId = wallet.Id,
          AdminId = adminId,
          Action = "extend_vip",
          Amount = 0,
          BalanceBefore = wallet.Balance,
          BalanceAfter = wallet.Balance,
          Reason = request.Reason ?? $"Gia hạn thêm {request.AdditionalDays} ngày",
          RelatedId = subscription.Id
        };
        _context.WalletAuditLogs.Add(auditLog);
      }

      await _context.SaveChangesAsync();

      // Audit log for VIP extension
      await _auditService.LogAsync(
        AuditActions.VipExtended,
        AuditActions.EntityTypes.UserSubscription,
        subscription.Id,
        new { endDate = oldEndDate, status = oldStatus },
        new { endDate = subscription.EndDate, status = subscription.Status, additionalDays = request.AdditionalDays, reason = request.Reason });

      return Ok(new { message = $"Đã gia hạn thêm {request.AdditionalDays} ngày thành công" });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error extending VIP subscription {SubscriptionId}", id);
      return StatusCode(500, new { message = "Lỗi khi gia hạn VIP" });
    }
  }

  // ==================== WALLET MANAGEMENT ====================

  /// <summary>
  /// Get all wallets (Admin only)
  /// </summary>
  [HttpGet("wallets")]
  [Authorize(Policy = PolicyNames.RequireAdminRole)]
  public async Task<ActionResult<object>> GetWallets(
    [FromQuery] int page = 1,
    [FromQuery] int pageSize = 20,
    [FromQuery] string? search = null,
    [FromQuery] string? sortBy = "balance")
  {
    try
    {
      var query = _context.Wallets
        .Include(w => w.User)
          .ThenInclude(u => u.Profile)
        .AsQueryable();

      if (!string.IsNullOrWhiteSpace(search))
      {
        query = query.Where(w =>
          w.User.FullName!.Contains(search) ||
          w.User.Email!.Contains(search));
      }

      var totalCount = await query.CountAsync();

      // Apply sorting
      query = sortBy switch
      {
        "balance" => query.OrderByDescending(w => w.Balance),
        "balance_asc" => query.OrderBy(w => w.Balance),
        "newest" => query.OrderByDescending(w => w.CreatedAt),
        _ => query.OrderByDescending(w => w.Balance)
      };

      var wallets = await query
        .Skip((page - 1) * pageSize)
        .Take(pageSize)
        .Select(w => new WalletListDto
        {
          Id = w.Id,
          UserId = w.UserId,
          UserFullName = w.User.FullName,
          UserEmail = w.User.Email,
          UserAvatar = w.User.Profile != null ? w.User.Profile.AvatarUrl : null,
          Balance = w.Balance,
          CreatedAt = w.CreatedAt,
          UpdatedAt = w.UpdatedAt,
          TotalTransactions = w.Transactions.Count,
          TotalDeposited = w.Transactions
            .Where(t => t.Type == "deposit" && t.Status == "completed")
            .Sum(t => t.Amount),
          TotalSpent = w.Transactions
            .Where(t => t.Type == "purchase" && t.Status == "completed")
            .Sum(t => Math.Abs(t.Amount)),
          IsVip = _context.UserSubscriptions
            .Any(s => s.UserId == w.UserId && s.Status == "active" && s.EndDate > DateTime.UtcNow),
          VipBadge = _context.UserSubscriptions
            .Where(s => s.UserId == w.UserId && s.Status == "active" && s.EndDate > DateTime.UtcNow)
            .Select(s => s.Package.Badge)
            .FirstOrDefault()
        })
        .ToListAsync();

      return Ok(new
      {
        wallets,
        totalCount,
        page,
        pageSize,
        totalPages = (int)Math.Ceiling((double)totalCount / pageSize)
      });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting wallets");
      return StatusCode(500, new { message = "Lỗi khi lấy danh sách ví" });
    }
  }

  /// <summary>
  /// Get wallet detail by user ID
  /// </summary>
  [HttpGet("wallets/{userId}")]
  [Authorize(Policy = PolicyNames.RequireAdminRole)]
  public async Task<ActionResult<WalletDetailDto>> GetWalletDetail(Guid userId)
  {
    try
    {
      var wallet = await _context.Wallets
        .Include(w => w.User)
          .ThenInclude(u => u.Profile)
        .Include(w => w.Transactions.OrderByDescending(t => t.CreatedAt).Take(20))
        .FirstOrDefaultAsync(w => w.UserId == userId);

      if (wallet == null)
        return NotFound(new { message = "Không tìm thấy ví của người dùng" });

      var auditLogs = await _context.WalletAuditLogs
        .Include(a => a.Admin)
        .Where(a => a.WalletId == wallet.Id)
        .OrderByDescending(a => a.CreatedAt)
        .Take(20)
        .Select(a => new WalletAuditLogDto
        {
          Id = a.Id,
          AdminId = a.AdminId,
          AdminName = a.Admin.FullName,
          Action = a.Action,
          Amount = a.Amount,
          BalanceBefore = a.BalanceBefore,
          BalanceAfter = a.BalanceAfter,
          Reason = a.Reason,
          CreatedAt = a.CreatedAt
        })
        .ToListAsync();

      var result = new WalletDetailDto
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
          .FirstOrDefaultAsync(),
        RecentTransactions = wallet.Transactions.Select(t => new TransactionListDto
        {
          Id = t.Id,
          WalletId = t.WalletId,
          UserId = wallet.UserId,
          UserFullName = wallet.User.FullName,
          UserEmail = wallet.User.Email,
          Type = t.Type,
          Amount = t.Amount,
          Description = t.Description,
          Status = t.Status,
          TransactionCode = t.TransactionCode,
          PaymentOrderCode = t.PaymentOrderCode,
          BankName = t.BankName,
          CreatedAt = t.CreatedAt,
          PaidAt = t.PaidAt
        }).ToList(),
        AuditLogs = auditLogs
      };

      return Ok(result);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting wallet detail for user {UserId}", userId);
      return StatusCode(500, new { message = "Lỗi khi lấy thông tin ví" });
    }
  }

  /// <summary>
  /// Adjust wallet balance (Admin only)
  /// </summary>
  [HttpPost("wallets/{userId}/adjust")]
  [Authorize(Policy = PolicyNames.RequireAdminRole)]
  public async Task<ActionResult> AdjustWalletBalance(Guid userId, [FromBody] AdjustBalanceRequest request)
  {
    try
    {
      var adminId = Guid.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value!);

      if (string.IsNullOrWhiteSpace(request.Reason))
        return BadRequest(new { message = "Vui lòng nhập lý do điều chỉnh" });

      var wallet = await _context.Wallets.FirstOrDefaultAsync(w => w.UserId == userId);
      if (wallet == null)
        return NotFound(new { message = "Không tìm thấy ví của người dùng" });

      var balanceBefore = wallet.Balance;
      wallet.Balance += request.Amount;
      wallet.UpdatedAt = DateTime.UtcNow;

      if (wallet.Balance < 0)
        return BadRequest(new { message = "Số dư ví không thể âm" });

      // Create transaction record
      var transaction = new Transaction
      {
        WalletId = wallet.Id,
        Type = request.Type,
        Amount = request.Amount,
        Description = $"[Admin] {request.Reason}",
        Status = "completed"
      };
      _context.Transactions.Add(transaction);

      // Create audit log
      var auditLog = new WalletAuditLog
      {
        WalletId = wallet.Id,
        AdminId = adminId,
        Action = "adjust_balance",
        Amount = request.Amount,
        BalanceBefore = balanceBefore,
        BalanceAfter = wallet.Balance,
        Reason = request.Reason,
        RelatedId = transaction.Id
      };
      _context.WalletAuditLogs.Add(auditLog);

      await _context.SaveChangesAsync();

      // Audit log for wallet adjustment
      await _auditService.LogAsync(
        AuditActions.WalletAdjustedByAdmin,
        AuditActions.EntityTypes.Wallet,
        wallet.Id,
        new { balance = balanceBefore },
        new { balance = wallet.Balance, amount = request.Amount, type = request.Type, reason = request.Reason });

      var actionText = request.Amount >= 0 ? "cộng" : "trừ";
      return Ok(new { 
        message = $"Đã {actionText} {Math.Abs(request.Amount):N0}đ vào ví thành công",
        newBalance = wallet.Balance
      });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error adjusting wallet balance for user {UserId}", userId);
      return StatusCode(500, new { message = "Lỗi khi điều chỉnh số dư ví" });
    }
  }

  /// <summary>
  /// Get all transactions (Admin only)
  /// </summary>
  [HttpGet("transactions")]
  [Authorize(Policy = PolicyNames.RequireAdminRole)]
  public async Task<ActionResult<object>> GetTransactions(
    [FromQuery] int page = 1,
    [FromQuery] int pageSize = 20,
    [FromQuery] string? type = null,
    [FromQuery] string? status = null,
    [FromQuery] string? search = null,
    [FromQuery] DateTime? fromDate = null,
    [FromQuery] DateTime? toDate = null)
  {
    try
    {
      var query = _context.Transactions
        .Include(t => t.Wallet)
          .ThenInclude(w => w.User)
        .AsQueryable();

      if (!string.IsNullOrEmpty(type))
        query = query.Where(t => t.Type == type);

      if (!string.IsNullOrEmpty(status))
        query = query.Where(t => t.Status == status);

      if (!string.IsNullOrWhiteSpace(search))
      {
        query = query.Where(t =>
          t.Wallet.User.FullName!.Contains(search) ||
          t.Wallet.User.Email!.Contains(search) ||
          t.TransactionCode!.Contains(search) ||
          t.Description!.Contains(search));
      }

      if (fromDate.HasValue)
        query = query.Where(t => t.CreatedAt >= fromDate.Value);

      if (toDate.HasValue)
        query = query.Where(t => t.CreatedAt <= toDate.Value);

      var totalCount = await query.CountAsync();
      var transactions = await query
        .OrderByDescending(t => t.CreatedAt)
        .Skip((page - 1) * pageSize)
        .Take(pageSize)
        .Select(t => new TransactionListDto
        {
          Id = t.Id,
          WalletId = t.WalletId,
          UserId = t.Wallet.UserId,
          UserFullName = t.Wallet.User.FullName,
          UserEmail = t.Wallet.User.Email,
          Type = t.Type,
          Amount = t.Amount,
          Description = t.Description,
          Status = t.Status,
          TransactionCode = t.TransactionCode,
          PaymentOrderCode = t.PaymentOrderCode,
          BankName = t.BankName,
          CreatedAt = t.CreatedAt,
          PaidAt = t.PaidAt
        })
        .ToListAsync();

      return Ok(new
      {
        transactions,
        totalCount,
        page,
        pageSize,
        totalPages = (int)Math.Ceiling((double)totalCount / pageSize)
      });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting transactions");
      return StatusCode(500, new { message = "Lỗi khi lấy danh sách giao dịch" });
    }
  }

  // ==================== REVENUE STATISTICS ====================

  /// <summary>
  /// Get revenue statistics (Admin only)
  /// </summary>
  [HttpGet("revenue-stats")]
  [Authorize(Policy = PolicyNames.RequireAdminRole)]
  public async Task<ActionResult<RevenueStatsDto>> GetRevenueStats([FromQuery] int days = 30)
  {
    try
    {
      var today = DateTime.UtcNow.Date;
      var startOfWeek = today.AddDays(-(int)today.DayOfWeek);
      var startOfMonth = new DateTime(today.Year, today.Month, 1);
      var startDate = today.AddDays(-days);

      // Get completed deposit transactions
      var allDeposits = await _context.Transactions
        .Where(t => t.Type == "deposit" && t.Status == "completed")
        .ToListAsync();

      var todayRevenue = allDeposits
        .Where(t => t.CreatedAt.Date == today)
        .Sum(t => t.Amount);

      var thisWeekRevenue = allDeposits
        .Where(t => t.CreatedAt.Date >= startOfWeek)
        .Sum(t => t.Amount);

      var thisMonthRevenue = allDeposits
        .Where(t => t.CreatedAt.Date >= startOfMonth)
        .Sum(t => t.Amount);

      var totalRevenue = allDeposits.Sum(t => t.Amount);

      // Transaction counts
      var todayTransactions = allDeposits.Count(t => t.CreatedAt.Date == today);
      var thisMonthTransactions = allDeposits.Count(t => t.CreatedAt.Date >= startOfMonth);
      var totalTransactions = allDeposits.Count;

      // VIP stats
      var activeVipUsers = await _context.UserSubscriptions
        .CountAsync(s => s.Status == "active" && s.EndDate > DateTime.UtcNow);

      var totalVipPurchases = await _context.Transactions
        .CountAsync(t => t.Type == "purchase" && t.Status == "completed" && t.Description!.Contains("VIP"));

      // Daily revenue for chart
      var dailyRevenue = await _context.Transactions
        .Where(t => t.Type == "deposit" && t.Status == "completed" && t.CreatedAt >= startDate)
        .GroupBy(t => t.CreatedAt.Date)
        .Select(g => new DailyRevenueDto
        {
          Date = g.Key,
          Revenue = g.Sum(t => t.Amount),
          Transactions = g.Count(),
          VipPurchases = 0
        })
        .OrderBy(d => d.Date)
        .ToListAsync();

      // Package revenue breakdown - lấy từ UserSubscription và VipPackage
      var packageRevenue = await _context.UserSubscriptions
        .Include(s => s.Package)
        .Where(s => s.Status != "cancelled") // Lấy tất cả subscription (active, expired, upgraded)
        .GroupBy(s => new { s.PackageId, s.Package.Name, s.Package.Badge })
        .Select(g => new PackageRevenueDto
        {
          PackageId = g.Key.PackageId,
          PackageName = g.Key.Name,
          Badge = g.Key.Badge,
          TotalSales = g.Count(),
          TotalRevenue = g.Sum(s => s.Package.Price)
        })
        .OrderByDescending(p => p.TotalRevenue)
        .ToListAsync();

      // Calculate percentages
      var totalPackageRevenue = packageRevenue.Sum(p => p.TotalRevenue);
      foreach (var pkg in packageRevenue)
      {
        pkg.Percentage = totalPackageRevenue > 0 
          ? Math.Round(pkg.TotalRevenue / totalPackageRevenue * 100, 1) 
          : 0;
      }

      var avgOrderValue = totalTransactions > 0 ? totalRevenue / totalTransactions : 0;

      return Ok(new RevenueStatsDto
      {
        TodayRevenue = todayRevenue,
        ThisWeekRevenue = thisWeekRevenue,
        ThisMonthRevenue = thisMonthRevenue,
        TotalRevenue = totalRevenue,
        TodayTransactions = todayTransactions,
        ThisMonthTransactions = thisMonthTransactions,
        TotalTransactions = totalTransactions,
        ActiveVipUsers = activeVipUsers,
        TotalVipPurchases = totalVipPurchases,
        AverageOrderValue = avgOrderValue,
        DailyRevenue = dailyRevenue,
        PackageRevenue = packageRevenue
      });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting revenue stats");
      return StatusCode(500, new { message = "Lỗi khi lấy thống kê doanh thu" });
    }
  }

  // ==================== AUDIT LOGS ====================

  /// <summary>
  /// Get all audit logs with filtering and pagination (Admin only)
  /// </summary>
  [HttpGet("audit-logs")]
  [Authorize(Policy = PolicyNames.RequireAdminRole)]
  public async Task<ActionResult<List<AuditLogDto>>> GetAuditLogs([FromQuery] AuditLogQueryRequest request)
  {
    try
    {
      var query = _context.AuditLogs
        .Include(a => a.User)
        .AsQueryable();

      // Apply filters
      if (request.UserId.HasValue)
      {
        query = query.Where(a => a.UserId == request.UserId.Value);
      }

      if (!string.IsNullOrWhiteSpace(request.UserSearch))
      {
        var searchTerm = request.UserSearch.ToLower();
        query = query.Where(a => a.UserName.ToLower().Contains(searchTerm));
      }

      if (!string.IsNullOrWhiteSpace(request.Action))
      {
        query = query.Where(a => a.Action == request.Action);
      }

      if (!string.IsNullOrWhiteSpace(request.EntityType))
      {
        query = query.Where(a => a.EntityType == request.EntityType);
      }

      if (!string.IsNullOrWhiteSpace(request.IpAddress))
      {
        query = query.Where(a => a.IpAddress != null && a.IpAddress.Contains(request.IpAddress));
      }

      if (request.StartDate.HasValue)
      {
        var startDateUtc = DateTime.SpecifyKind(request.StartDate.Value, DateTimeKind.Utc);
        query = query.Where(a => a.CreatedAt >= startDateUtc);
      }

      if (request.EndDate.HasValue)
      {
        var endDateUtc = DateTime.SpecifyKind(request.EndDate.Value.AddDays(1), DateTimeKind.Utc);
        query = query.Where(a => a.CreatedAt < endDateUtc);
      }

      var totalCount = await query.CountAsync();

      var logs = await query
        .OrderByDescending(a => a.CreatedAt)
        .Skip((request.Page - 1) * request.PageSize)
        .Take(request.PageSize)
        .Select(a => new AuditLogDto
        {
          Id = a.Id,
          UserId = a.UserId,
          UserName = a.UserName,
          Action = a.Action,
          ActionDisplayName = AuditActions.GetDisplayName(a.Action),
          EntityType = a.EntityType,
          EntityId = a.EntityId,
          OldValues = a.OldValues,
          NewValues = a.NewValues,
          IpAddress = a.IpAddress,
          UserAgent = a.UserAgent,
          CreatedAt = a.CreatedAt
        })
        .ToListAsync();

      Response.Headers.Append("X-Total-Count", totalCount.ToString());
      Response.Headers.Append("X-Page", request.Page.ToString());
      Response.Headers.Append("X-Page-Size", request.PageSize.ToString());

      return Ok(logs);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting audit logs");
      return StatusCode(500, new { message = "Lỗi khi lấy nhật ký hệ thống" });
    }
  }

  /// <summary>
  /// Get all available audit actions for filter dropdown
  /// </summary>
  [HttpGet("audit-logs/actions")]
  [Authorize(Policy = PolicyNames.RequireAdminRole)]
  public ActionResult<List<AuditActionDto>> GetAuditActions()
  {
    var actions = AuditActions.GetAllActions()
      .Select(a => new AuditActionDto { Value = a.Value, DisplayName = a.DisplayName })
      .ToList();

    return Ok(actions);
  }

  /// <summary>
  /// Get all entity types for filter dropdown
  /// </summary>
  [HttpGet("audit-logs/entity-types")]
  [Authorize(Policy = PolicyNames.RequireAdminRole)]
  public ActionResult<List<string>> GetEntityTypes()
  {
    var entityTypes = new List<string>
    {
      AuditActions.EntityTypes.User,
      AuditActions.EntityTypes.Listing,
      AuditActions.EntityTypes.Wallet,
      AuditActions.EntityTypes.UserSubscription,
      AuditActions.EntityTypes.UserReport,
      AuditActions.EntityTypes.ListingReport,
      AuditActions.EntityTypes.Category,
      AuditActions.EntityTypes.Profile
    };

    return Ok(entityTypes);
  }

  /// <summary>
  /// Export audit logs to Excel (Admin only, max 5000 records)
  /// </summary>
  [HttpPost("audit-logs/export")]
  [Authorize(Policy = PolicyNames.RequireAdminRole)]
  public async Task<ActionResult> ExportAuditLogs([FromBody] AuditLogExportRequest request)
  {
    try
    {
      var query = _context.AuditLogs.AsQueryable();

      // Apply same filters as GetAuditLogs
      if (request.UserId.HasValue)
      {
        query = query.Where(a => a.UserId == request.UserId.Value);
      }

      if (!string.IsNullOrWhiteSpace(request.UserSearch))
      {
        var searchTerm = request.UserSearch.ToLower();
        query = query.Where(a => a.UserName.ToLower().Contains(searchTerm));
      }

      if (!string.IsNullOrWhiteSpace(request.Action))
      {
        query = query.Where(a => a.Action == request.Action);
      }

      if (!string.IsNullOrWhiteSpace(request.EntityType))
      {
        query = query.Where(a => a.EntityType == request.EntityType);
      }

      if (!string.IsNullOrWhiteSpace(request.IpAddress))
      {
        query = query.Where(a => a.IpAddress != null && a.IpAddress.Contains(request.IpAddress));
      }

      if (request.StartDate.HasValue)
      {
        var startDateUtc = DateTime.SpecifyKind(request.StartDate.Value, DateTimeKind.Utc);
        query = query.Where(a => a.CreatedAt >= startDateUtc);
      }

      if (request.EndDate.HasValue)
      {
        var endDateUtc = DateTime.SpecifyKind(request.EndDate.Value.AddDays(1), DateTimeKind.Utc);
        query = query.Where(a => a.CreatedAt < endDateUtc);
      }

      // Limit to max records
      var maxRecords = Math.Min(request.MaxRecords, 5000);
      var logs = await query
        .OrderByDescending(a => a.CreatedAt)
        .Take(maxRecords)
        .ToListAsync();

      // Create Excel file using EPPlus
      using var package = new OfficeOpenXml.ExcelPackage();
      var worksheet = package.Workbook.Worksheets.Add("Audit Logs");

      // Headers
      worksheet.Cells[1, 1].Value = "ID";
      worksheet.Cells[1, 2].Value = "Người thực hiện";
      worksheet.Cells[1, 3].Value = "User ID";
      worksheet.Cells[1, 4].Value = "Hành động";
      worksheet.Cells[1, 5].Value = "Loại đối tượng";
      worksheet.Cells[1, 6].Value = "Entity ID";
      worksheet.Cells[1, 7].Value = "Giá trị cũ";
      worksheet.Cells[1, 8].Value = "Giá trị mới";
      worksheet.Cells[1, 9].Value = "Địa chỉ IP";
      worksheet.Cells[1, 10].Value = "User Agent";
      worksheet.Cells[1, 11].Value = "Thời gian";

      // Style headers
      using (var range = worksheet.Cells[1, 1, 1, 11])
      {
        range.Style.Font.Bold = true;
        range.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
        range.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.LightGray);
      }

      // Data
      for (int i = 0; i < logs.Count; i++)
      {
        var log = logs[i];
        var row = i + 2;

        worksheet.Cells[row, 1].Value = log.Id.ToString();
        worksheet.Cells[row, 2].Value = log.UserName;
        worksheet.Cells[row, 3].Value = log.UserId.ToString();
        worksheet.Cells[row, 4].Value = AuditActions.GetDisplayName(log.Action);
        worksheet.Cells[row, 5].Value = log.EntityType;
        worksheet.Cells[row, 6].Value = log.EntityId?.ToString() ?? "";
        worksheet.Cells[row, 7].Value = FormatJsonForExcel(log.OldValues);
        worksheet.Cells[row, 8].Value = FormatJsonForExcel(log.NewValues);
        worksheet.Cells[row, 9].Value = log.IpAddress ?? "";
        worksheet.Cells[row, 10].Value = log.UserAgent ?? "";
        worksheet.Cells[row, 11].Value = log.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss");
      }

      // Auto-fit columns
      worksheet.Cells.AutoFitColumns();

      // Set column width limits
      worksheet.Column(7).Width = Math.Min(worksheet.Column(7).Width, 50);
      worksheet.Column(8).Width = Math.Min(worksheet.Column(8).Width, 50);
      worksheet.Column(10).Width = Math.Min(worksheet.Column(10).Width, 40);

      var fileName = $"audit-logs-{DateTime.UtcNow:yyyyMMdd-HHmmss}.xlsx";
      var content = package.GetAsByteArray();

      return File(content, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error exporting audit logs");
      return StatusCode(500, new { message = "Lỗi khi xuất nhật ký hệ thống" });
    }
  }

  private static string FormatJsonForExcel(string? json)
  {
    if (string.IsNullOrEmpty(json)) return "";
    
    try
    {
      // Pretty print JSON for readability in Excel
      var doc = System.Text.Json.JsonDocument.Parse(json);
      return System.Text.Json.JsonSerializer.Serialize(doc, new System.Text.Json.JsonSerializerOptions 
      { 
        WriteIndented = true 
      });
    }
    catch
    {
      return json;
    }
  }
}

