using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Data;
using student_room_finder_api.DTOs;
using student_room_finder_api.Models;
using System.Security.Claims;

namespace student_room_finder_api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ListingsController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<ListingsController> _logger;

        public ListingsController(ApplicationDbContext context, ILogger<ListingsController> logger)
        {
            _context = context;
            _logger = logger;
        }

        [HttpGet("categories")]
        public async Task<ActionResult<IEnumerable<CategoryDto>>> GetCategories()
        {
            try
            {
                var categories = await _context.Categories
                    .Select(c => new CategoryDto
                    {
                        Id = c.Id,
                        Name = c.Name,
                        Description = c.Description
                    })
                    .ToListAsync();

                return Ok(categories);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting categories");
                return StatusCode(500, new { message = "Lỗi khi lấy danh sách loại tin" });
            }
        }

        [HttpPost]
        [Authorize]
        public async Task<ActionResult<CreateListingResponse>> CreateListing(CreateListingRequest request)
        {
            try
            {
                var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(userIdClaim, out var userId))
                {
                    return Unauthorized(new CreateListingResponse
                    {
                        Success = false,
                        Message = "Không thể xác định người dùng"
                    });
                }

                // Validate category exists
                var category = await _context.Categories.FindAsync(request.CategoryId);
                if (category == null)
                {
                    return BadRequest(new CreateListingResponse
                    {
                        Success = false,
                        Message = "Loại tin không tồn tại"
                    });
                }

                // Create new listing
                var listing = new Listing
                {
                    UserId = userId,
                    CategoryId = request.CategoryId,
                    Title = request.Title,
                    Description = request.Description,
                    City = request.City,
                    District = request.District,
                    Ward = request.Ward,
                    Street = request.Street,
                    StreetNumber = request.StreetNumber,
                    Area = request.Area,
                    RentPrice = request.RentPrice,
                    Deposit = request.Deposit,
                    ImageUrls = request.ImageUrls,
                    Status = request.Status,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                _context.Listings.Add(listing);
                await _context.SaveChangesAsync();

                // Create listing images if provided
                if (request.ImageUrls != null && request.ImageUrls.Length > 0)
                {
                    var listingImages = request.ImageUrls.Select((url, index) => new ListingImage
                    {
                        ListingId = listing.Id,
                        ImageUrl = url,
                        IsPrimary = index == 0 // First image is primary
                    }).ToList();

                    _context.ListingImages.AddRange(listingImages);
                    await _context.SaveChangesAsync();
                }

                // Get user info for response
                var user = await _context.Users
                    .Include(u => u.Profile)
                    .FirstOrDefaultAsync(u => u.Id == userId);

                var response = new CreateListingResponse
                {
                    Success = true,
                    Message = "Tạo bài đăng thành công",
                    Listing = new ListingDto
                    {
                        Id = listing.Id,
                        CategoryId = listing.CategoryId,
                        CategoryName = category.Name,
                        Title = listing.Title,
                        Description = listing.Description,
                        City = listing.City,
                        District = listing.District,
                        Ward = listing.Ward,
                        Street = listing.Street,
                        StreetNumber = listing.StreetNumber,
                        Area = listing.Area,
                        RentPrice = listing.RentPrice,
                        Deposit = listing.Deposit,
                        ImageUrls = listing.ImageUrls,
                        Status = listing.Status,
                        CreatedAt = listing.CreatedAt,
                        UpdatedAt = listing.UpdatedAt,
                        User = user != null ? new UserDto
                        {
                            Id = user.Id,
                            Username = user.FullName, // Use FullName as Username
                            FullName = user.FullName,
                            Email = user.Email,
                            Phone = user.Phone,
                            Picture = user.Profile?.AvatarUrl,
                            CreatedAt = user.CreatedAt,
                            Roles = new List<string>() // Will be populated if needed
                        } : null
                    }
                };

                return Ok(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating listing");
                return StatusCode(500, new CreateListingResponse
                {
                    Success = false,
                    Message = "Lỗi khi tạo bài đăng"
                });
            }
        }

        [HttpGet("{id}")]
        public async Task<ActionResult<ListingDto>> GetListing(Guid id)
        {
            try
            {
                var listing = await _context.Listings
                    .Include(l => l.Category)
                    .Include(l => l.User)
                        .ThenInclude(u => u.Profile)
                    .Include(l => l.ListingImages)
                    .FirstOrDefaultAsync(l => l.Id == id);

                if (listing == null)
                {
                    return NotFound(new { message = "Không tìm thấy bài đăng" });
                }

                var listingDto = new ListingDto
                {
                    Id = listing.Id,
                    CategoryId = listing.CategoryId,
                    CategoryName = listing.Category?.Name,
                    Title = listing.Title,
                    Description = listing.Description,
                    City = listing.City,
                    District = listing.District,
                    Ward = listing.Ward,
                    Street = listing.Street,
                    StreetNumber = listing.StreetNumber,
                    Area = listing.Area,
                    RentPrice = listing.RentPrice,
                    Deposit = listing.Deposit,
                    ImageUrls = listing.ImageUrls,
                    Status = listing.Status,
                    CreatedAt = listing.CreatedAt,
                    UpdatedAt = listing.UpdatedAt,
                    User = listing.User != null ? new UserDto
                    {
                        Id = listing.User.Id,
                        Username = listing.User.FullName, // Use FullName as Username
                        FullName = listing.User.FullName,
                        Email = listing.User.Email,
                        Phone = listing.User.Phone,
                        Picture = listing.User.Profile?.AvatarUrl,
                        CreatedAt = listing.User.CreatedAt,
                        Roles = new List<string>() // Will be populated if needed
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

        [HttpGet]
        public async Task<ActionResult<IEnumerable<ListingDto>>> GetListings(
            [FromQuery] int? categoryId = null,
            [FromQuery] string? city = null,
            [FromQuery] string? district = null,
            [FromQuery] string? status = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10)
        {
            try
            {
                var query = _context.Listings
                    .Include(l => l.Category)
                    .Include(l => l.User)
                        .ThenInclude(u => u.Profile)
                    .AsQueryable();

                if (categoryId.HasValue)
                    query = query.Where(l => l.CategoryId == categoryId.Value);

                if (!string.IsNullOrEmpty(city))
                    query = query.Where(l => l.City.Contains(city));

                if (!string.IsNullOrEmpty(district))
                    query = query.Where(l => l.District.Contains(district));

                if (!string.IsNullOrEmpty(status))
                    query = query.Where(l => l.Status == status);

                var totalCount = await query.CountAsync();

                var listings = await query
                    .OrderByDescending(l => l.CreatedAt)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .Select(l => new ListingDto
                    {
                        Id = l.Id,
                        CategoryId = l.CategoryId,
                        CategoryName = l.Category != null ? l.Category.Name : null,
                        Title = l.Title,
                        Description = l.Description,
                        City = l.City,
                        District = l.District,
                        Ward = l.Ward,
                        Street = l.Street,
                        StreetNumber = l.StreetNumber,
                        Area = l.Area,
                        RentPrice = l.RentPrice,
                        Deposit = l.Deposit,
                        ImageUrls = l.ImageUrls,
                        Status = l.Status,
                        CreatedAt = l.CreatedAt,
                        UpdatedAt = l.UpdatedAt,
                        User = l.User != null ? new UserDto
                        {
                            Id = l.User.Id,
                            Username = l.User.FullName, // Use FullName as Username
                            FullName = l.User.FullName,
                            Email = l.User.Email,
                            Phone = l.User.Phone,
                            Picture = l.User.Profile != null ? l.User.Profile.AvatarUrl : null,
                            CreatedAt = l.User.CreatedAt,
                            Roles = new List<string>() // Will be populated if needed
                        } : null
                    })
                    .ToListAsync();

                return Ok(new
                {
                    listings,
                    totalCount,
                    page,
                    pageSize,
                    totalPages = (int)Math.Ceiling((double)totalCount / pageSize)
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting listings");
                return StatusCode(500, new { message = "Lỗi khi lấy danh sách bài đăng" });
            }
        }

        [HttpPut("{id}/images")]
        [Authorize]
        public async Task<ActionResult> UpdateListingImages(Guid id, [FromBody] UpdateListingImagesRequest request)
        {
            try
            {
                var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(userIdClaim, out var userId))
                {
                    return Unauthorized(new { message = "Không thể xác định người dùng" });
                }

                var listing = await _context.Listings.FindAsync(id);
                if (listing == null)
                {
                    return NotFound(new { message = "Không tìm thấy bài đăng" });
                }

                // Check if user owns this listing
                if (listing.UserId != userId)
                {
                    return Forbid();
                }

                // Update image URLs
                listing.ImageUrls = request.ImageUrls?.ToArray();
                listing.UpdatedAt = DateTime.UtcNow;

                await _context.SaveChangesAsync();

                // Update listing images table
                if (request.ImageUrls != null && request.ImageUrls.Length > 0)
                {
                    // Remove old images
                    var oldImages = _context.ListingImages.Where(img => img.ListingId == id);
                    _context.ListingImages.RemoveRange(oldImages);

                    // Add new images
                    var listingImages = request.ImageUrls.Select((url, index) => new ListingImage
                    {
                        ListingId = id,
                        ImageUrl = url,
                        IsPrimary = index == 0
                    }).ToList();

                    _context.ListingImages.AddRange(listingImages);
                    await _context.SaveChangesAsync();
                }

                return Ok(new { success = true, message = "Cập nhật hình ảnh thành công" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating listing images {Id}", id);
                return StatusCode(500, new { message = "Lỗi khi cập nhật hình ảnh" });
            }
        }
    }
}
