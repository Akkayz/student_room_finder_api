using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Authorization;
using student_room_finder_api.Data;
using student_room_finder_api.DTOs.Admin;
using student_room_finder_api.Models;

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
        .OrderBy(c => c.DisplayOrder)
        .Select(c => new CategoryDto
        {
          CategoryId = c.Id,
          Name = c.Name,
          Description = c.Description,
          IconUrl = c.IconUrl,
          DisplayOrder = c.DisplayOrder,
          IsActive = c.IsActive,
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
        Description = request.Description,
        IconUrl = request.IconUrl,
        DisplayOrder = request.DisplayOrder,
        IsActive = true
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
      category.IconUrl = request.IconUrl;
      category.DisplayOrder = request.DisplayOrder;
      category.IsActive = request.IsActive;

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
}

