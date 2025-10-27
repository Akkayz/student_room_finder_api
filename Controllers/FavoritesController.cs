using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Data;
using student_room_finder_api.DTOs;
using student_room_finder_api.Models;
using System.Security.Claims;

namespace student_room_finder_api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize] // All favorite endpoints require authentication
public class FavoritesController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<FavoritesController> _logger;

    public FavoritesController(ApplicationDbContext context, ILogger<FavoritesController> logger)
    {
        _context = context;
        _logger = logger;
    }

    /// <summary>
    /// Get all favorites for current user
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<GetFavoritesResponse>> GetMyFavorites()
    {
        try
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdClaim, out var userId))
            {
                return Unauthorized(new { message = "Không thể xác định người dùng" });
            }

            var favorites = await _context.Favorites
                .Include(f => f.Listing)
                .Where(f => f.UserId == userId)
                .OrderByDescending(f => f.CreatedAt)
                .Select(f => new FavoriteDto
                {
                    Id = f.Id,
                    UserId = f.UserId,
                    ListingId = f.ListingId,
                    CreatedAt = f.CreatedAt,
                    ListingTitle = f.Listing != null ? f.Listing.Title : null,
                    ListingCity = f.Listing != null ? f.Listing.City : null,
                    ListingDistrict = f.Listing != null ? f.Listing.District : null,
                    ListingWard = f.Listing != null ? f.Listing.Ward : null,
                    ListingRentPrice = f.Listing != null ? f.Listing.RentPrice : null,
                    ListingImageUrls = f.Listing != null ? f.Listing.ImageUrls : null,
                    ListingStatus = f.Listing != null ? f.Listing.Status : null
                })
                .ToListAsync();

            return Ok(new GetFavoritesResponse
            {
                Favorites = favorites,
                TotalCount = favorites.Count
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting favorites");
            return StatusCode(500, new { message = "Lỗi khi tải danh sách yêu thích" });
        }
    }

    /// <summary>
    /// Check if a listing is favorited by current user
    /// </summary>
    [HttpGet("check/{listingId}")]
    public async Task<ActionResult<CheckFavoriteResponse>> CheckFavorite(Guid listingId)
    {
        try
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdClaim, out var userId))
            {
                return Unauthorized(new { message = "Không thể xác định người dùng" });
            }

            var isFavorited = await _context.Favorites
                .AnyAsync(f => f.UserId == userId && f.ListingId == listingId);

            return Ok(new CheckFavoriteResponse
            {
                IsFavorited = isFavorited
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking favorite status");
            return StatusCode(500, new { message = "Lỗi khi kiểm tra trạng thái yêu thích" });
        }
    }

    /// <summary>
    /// Add a listing to favorites (toggle functionality)
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<FavoriteResponse>> AddFavorite([FromBody] AddFavoriteRequest request)
    {
        try
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdClaim, out var userId))
            {
                return Unauthorized(new FavoriteResponse
                {
                    Success = false,
                    Message = "Không thể xác định người dùng"
                });
            }

            // Check if listing exists and is published
            var listing = await _context.Listings.FindAsync(request.ListingId);
            if (listing == null)
            {
                return NotFound(new FavoriteResponse
                {
                    Success = false,
                    Message = "Không tìm thấy bài đăng"
                });
            }

            // Check if already favorited
            var existingFavorite = await _context.Favorites
                .FirstOrDefaultAsync(f => f.UserId == userId && f.ListingId == request.ListingId);

            if (existingFavorite != null)
            {
                return Ok(new FavoriteResponse
                {
                    Success = true,
                    Message = "Bài đăng đã có trong danh sách yêu thích",
                    IsFavorited = true
                });
            }

            // Add to favorites
            var favorite = new Favorite
            {
                UserId = userId,
                ListingId = request.ListingId,
                CreatedAt = DateTime.UtcNow
            };

            _context.Favorites.Add(favorite);
            await _context.SaveChangesAsync();

            return Ok(new FavoriteResponse
            {
                Success = true,
                Message = "Đã thêm vào danh sách yêu thích",
                IsFavorited = true
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error adding favorite");
            return StatusCode(500, new FavoriteResponse
            {
                Success = false,
                Message = "Lỗi khi thêm vào yêu thích"
            });
        }
    }

    /// <summary>
    /// Remove a listing from favorites
    /// </summary>
    [HttpDelete("{listingId}")]
    public async Task<ActionResult<FavoriteResponse>> RemoveFavorite(Guid listingId)
    {
        try
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdClaim, out var userId))
            {
                return Unauthorized(new FavoriteResponse
                {
                    Success = false,
                    Message = "Không thể xác định người dùng"
                });
            }

            var favorite = await _context.Favorites
                .FirstOrDefaultAsync(f => f.UserId == userId && f.ListingId == listingId);

            if (favorite == null)
            {
                return NotFound(new FavoriteResponse
                {
                    Success = false,
                    Message = "Không tìm thấy trong danh sách yêu thích"
                });
            }

            _context.Favorites.Remove(favorite);
            await _context.SaveChangesAsync();

            return Ok(new FavoriteResponse
            {
                Success = true,
                Message = "Đã xóa khỏi danh sách yêu thích",
                IsFavorited = false
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error removing favorite");
            return StatusCode(500, new FavoriteResponse
            {
                Success = false,
                Message = "Lỗi khi xóa khỏi yêu thích"
            });
        }
    }

    /// <summary>
    /// Toggle favorite status (add if not exists, remove if exists)
    /// </summary>
    [HttpPost("toggle")]
    public async Task<ActionResult<FavoriteResponse>> ToggleFavorite([FromBody] AddFavoriteRequest request)
    {
        try
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdClaim, out var userId))
            {
                return Unauthorized(new FavoriteResponse
                {
                    Success = false,
                    Message = "Không thể xác định người dùng"
                });
            }

            // Check if listing exists
            var listing = await _context.Listings.FindAsync(request.ListingId);
            if (listing == null)
            {
                return NotFound(new FavoriteResponse
                {
                    Success = false,
                    Message = "Không tìm thấy bài đăng"
                });
            }

            // Check if already favorited
            var existingFavorite = await _context.Favorites
                .FirstOrDefaultAsync(f => f.UserId == userId && f.ListingId == request.ListingId);

            if (existingFavorite != null)
            {
                // Remove from favorites
                _context.Favorites.Remove(existingFavorite);
                await _context.SaveChangesAsync();

                return Ok(new FavoriteResponse
                {
                    Success = true,
                    Message = "Đã xóa khỏi danh sách yêu thích",
                    IsFavorited = false
                });
            }
            else
            {
                // Add to favorites
                var favorite = new Favorite
                {
                    UserId = userId,
                    ListingId = request.ListingId,
                    CreatedAt = DateTime.UtcNow
                };

                _context.Favorites.Add(favorite);
                await _context.SaveChangesAsync();

                return Ok(new FavoriteResponse
                {
                    Success = true,
                    Message = "Đã thêm vào danh sách yêu thích",
                    IsFavorited = true
                });
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error toggling favorite");
            return StatusCode(500, new FavoriteResponse
            {
                Success = false,
                Message = "Lỗi khi thay đổi trạng thái yêu thích"
            });
        }
    }
}

