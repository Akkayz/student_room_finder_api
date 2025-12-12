using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Data;
using student_room_finder_api.DTOs;
using student_room_finder_api.Models;
using student_room_finder_api.Services;
using System.Security.Claims;

namespace student_room_finder_api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ListingsController : ControllerBase
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<ListingsController> _logger;
        private readonly ICloudinaryService _cloudinaryService;
        private readonly IVipService _vipService;
        private readonly IGeocodingService _geocodingService;

        public ListingsController(
            ApplicationDbContext context, 
            ILogger<ListingsController> logger,
            ICloudinaryService cloudinaryService,
            IVipService vipService,
            IGeocodingService geocodingService)
        {
            _context = context;
            _logger = logger;
            _cloudinaryService = cloudinaryService;
            _vipService = vipService;
            _geocodingService = geocodingService;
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

        [HttpGet("locations")]
        [ProducesResponseType(typeof(object), 200)]
        public async Task<ActionResult<object>> GetLocations()
        {
            try
            {
                // Load full location data from JSON file (new format after merge)
                var jsonPath = Path.Combine(Directory.GetCurrentDirectory(), "Data", "danh_sach_tinh_thanh.json");
                if (!System.IO.File.Exists(jsonPath))
                {
                    _logger.LogWarning("Vietnam locations JSON file not found at {Path}", jsonPath);
                    return StatusCode(500, new { message = "Không tìm thấy dữ liệu địa điểm" });
                }

                var jsonContent = await System.IO.File.ReadAllTextAsync(jsonPath);
                
                // New format: array of provinces with wards
                var provinces = System.Text.Json.JsonSerializer.Deserialize<List<ProvinceLocation>>(jsonContent);

                if (provinces == null || provinces.Count == 0)
                {
                    return StatusCode(500, new { message = "Lỗi khi đọc dữ liệu địa điểm" });
                }

                // Extract cities (provinces) and wards by city
                var cities = provinces.Select(p => p.Name).Distinct().OrderBy(c => c).ToList();
                var wardsByCity = new Dictionary<string, List<string>>();

                foreach (var province in provinces)
                {
                    if (!wardsByCity.ContainsKey(province.Name))
                    {
                        wardsByCity[province.Name] = new List<string>();
                    }

                    if (province.Wards != null && province.Wards.Count > 0)
                    {
                        foreach (var ward in province.Wards)
                        {
                            if (!wardsByCity[province.Name].Contains(ward.Name))
                            {
                                wardsByCity[province.Name].Add(ward.Name);
                            }
                        }
                    }
                }

                // Sort wards for each city
                var sortedWardsByCity = wardsByCity.ToDictionary(
                    kvp => kvp.Key,
                    kvp => kvp.Value.OrderBy(w => w).ToList()
                );

                var result = new
                {
                    cities = cities,
                    wardsByCity = sortedWardsByCity
                };

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting locations");
                return StatusCode(500, new { message = "Lỗi khi lấy danh sách địa điểm" });
            }
        }

        // Helper classes for JSON deserialization
        private class ProvinceLocation
        {
            public string ProvinceCode { get; set; } = string.Empty;
            public string Name { get; set; } = string.Empty;
            public string ShortName { get; set; } = string.Empty;
            public string Code { get; set; } = string.Empty;
            public string PlaceType { get; set; } = string.Empty;
            public List<WardLocation>? Wards { get; set; }
        }

        private class WardLocation
        {
            public string WardCode { get; set; } = string.Empty;
            public string Name { get; set; } = string.Empty;
            public string ProvinceCode { get; set; } = string.Empty;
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

                // Kiểm tra giới hạn bài đăng theo VIP tier
                var (canPost, reason) = await _vipService.CanCreateListingAsync(userId);
                if (!canPost)
                {
                    return BadRequest(new CreateListingResponse
                    {
                        Success = false,
                        Message = reason ?? "Bạn đã đạt giới hạn bài đăng trong tháng"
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

                // Kiểm tra auto-approve cho VIP Silver/Gold
                var shouldAutoApprove = await _vipService.ShouldAutoApproveAsync(userId);
                // VIP với auto-approve -> published, còn lại giữ nguyên status từ request (pending/draft)
                var listingStatus = shouldAutoApprove ? "published" : request.Status;

                // Validate status - chỉ cho phép các giá trị hợp lệ
                var validStatuses = new[] { "draft", "pending", "published", "rejected", "hidden", "archived" };
                if (!validStatuses.Contains(listingStatus))
                {
                    listingStatus = "pending"; // Default to pending if invalid
                }

                // Lấy priority level cho VIP
                var priorityLevel = await _vipService.GetPriorityLevelAsync(userId);

                // Tự động lấy tọa độ từ địa chỉ (Geocoding)
                decimal? latitude = null;
                decimal? longitude = null;
                var fullAddress = $"{request.Street}, {request.Ward}, {request.City}, Vietnam";
                _logger.LogInformation("Geocoding address: {Address}", fullAddress);
                
                var (lat, lng) = await _geocodingService.GetCoordinatesAsync(fullAddress);
                if (lat.HasValue && lng.HasValue)
                {
                    latitude = lat;
                    longitude = lng;
                    _logger.LogInformation("Geocoding successful: ({Lat}, {Lng})", latitude, longitude);
                }
                else
                {
                    _logger.LogWarning("Could not geocode address: {Address}", fullAddress);
                }

                // Create new listing
                var listing = new Listing
                {
                    UserId = userId,
                    CategoryId = request.CategoryId,
                    Title = request.Title,
                    Description = request.Description,
                    City = request.City,
                    Ward = request.Ward,
                    Street = request.Street,
                    StreetNumber = request.StreetNumber,
                    Latitude = latitude,
                    Longitude = longitude,
                    Area = request.Area,
                    RentPrice = request.RentPrice,
                    Deposit = request.Deposit,
                    ImageUrls = request.ImageUrls,
                    Status = listingStatus,
                    PriorityLevel = priorityLevel,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow,
                    ExpiresAt = DateTime.UtcNow.AddDays(30) // Hết hạn sau 30 ngày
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

        [HttpGet("{id:guid}")]
        public async Task<ActionResult<ListingDto>> GetListing(Guid id)
        {
            try
            {
                var listing = await _context.Listings
                    .Include(l => l.Category)
                    .Include(l => l.User)
                        .ThenInclude(u => u.Profile)
                    .Include(l => l.ListingImages)
                    .FirstOrDefaultAsync(l => l.Id == id && l.DeletedAt == null);

                if (listing == null)
                {
                    return NotFound(new { message = "Không tìm thấy bài đăng" });
                }

                // Check access permission for non-published listings
                if (listing.Status != "published")
                {
                    // Get current user ID if authenticated
                    var currentUserId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                    var isOwner = currentUserId != null && listing.UserId.ToString() == currentUserId;
                    
                    // Check if user is Admin or Staff
                    var isAdminOrStaff = User.IsInRole("Admin") || User.IsInRole("Staff");
                    
                    // Only owner or Admin/Staff can view non-published listings
                    if (!isOwner && !isAdminOrStaff)
                    {
                        return NotFound(new { message = "Bài đăng không tồn tại hoặc đã bị ẩn" });
                    }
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

                var listingDto = new ListingDto
                {
                    Id = listing.Id,
                    CategoryId = listing.CategoryId,
                    CategoryName = listing.Category?.Name,
                    Title = listing.Title,
                    Description = listing.Description,
                    City = listing.City,
                    Ward = listing.Ward,
                    Street = listing.Street,
                    StreetNumber = listing.StreetNumber,
                    Area = listing.Area,
                    RentPrice = listing.RentPrice,
                    Deposit = listing.Deposit,
                    ImageUrls = listing.ImageUrls,
                    Status = listing.Status,
                    HiddenReason = listing.HiddenReason, // Include hidden reason
                    CreatedAt = listing.CreatedAt,
                    UpdatedAt = listing.UpdatedAt,
                    ExpiresAt = listing.ExpiresAt, // Ngày hết hạn bài đăng
                    RejectionReason = rejectionReason,
                    RejectionDate = rejectionDate,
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

                // Lưu lịch sử xem tin nếu người dùng đã đăng nhập
                var viewerIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (Guid.TryParse(viewerIdClaim, out var viewerId) && viewerId != listing.UserId && listing.Status == "published")
                {
                    try
                    {
                        // Kiểm tra xem đã có lịch sử xem chưa
                        var existingView = await _context.ViewHistories
                            .FirstOrDefaultAsync(vh => vh.UserId == viewerId && vh.ListingId == id);

                        if (existingView != null)
                        {
                            // Cập nhật thời gian xem
                            existingView.ViewedAt = DateTime.UtcNow;
                        }
                        else
                        {
                            // Thêm mới lịch sử xem
                            var viewHistory = new ViewHistory
                            {
                                UserId = viewerId,
                                ListingId = id,
                                ViewedAt = DateTime.UtcNow
                            };
                            _context.ViewHistories.Add(viewHistory);

                            // Giới hạn tối đa 100 bản ghi lịch sử xem
                            var viewCount = await _context.ViewHistories
                                .CountAsync(vh => vh.UserId == viewerId);

                            if (viewCount >= 100)
                            {
                                // Xóa bản ghi cũ nhất
                                var oldestView = await _context.ViewHistories
                                    .Where(vh => vh.UserId == viewerId)
                                    .OrderBy(vh => vh.ViewedAt)
                                    .FirstAsync();
                                _context.ViewHistories.Remove(oldestView);
                            }
                        }

                        await _context.SaveChangesAsync();
                    }
                    catch (Exception viewEx)
                    {
                        // Log nhưng không làm fail request chính
                        _logger.LogWarning(viewEx, "Failed to save view history for user {UserId} and listing {ListingId}", viewerId, id);
                    }
                }

                return Ok(listingDto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting listing {Id}", id);
                return StatusCode(500, new { message = "Lỗi khi lấy thông tin bài đăng" });
            }
        }

        /// <summary>
        /// Lấy lịch sử xem tin của người dùng hiện tại
        /// </summary>
        [HttpGet("view-history")]
        [Authorize]
        public async Task<ActionResult<object>> GetViewHistory(
            [FromQuery] int page = 1, 
            [FromQuery] int pageSize = 20)
        {
            try
            {
                var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(userIdClaim, out var userId))
                {
                    return Unauthorized(new { success = false, message = "Không thể xác định người dùng" });
                }

                // Limit pageSize
                if (pageSize > 50) pageSize = 50;
                if (pageSize < 1) pageSize = 20;
                if (page < 1) page = 1;

                var query = _context.ViewHistories
                    .Where(vh => vh.UserId == userId)
                    .Include(vh => vh.Listing)
                        .ThenInclude(l => l.Category)
                    .Include(vh => vh.Listing)
                        .ThenInclude(l => l.ListingImages)
                    .Where(vh => vh.Listing.DeletedAt == null)
                    .OrderByDescending(vh => vh.ViewedAt);

                var totalCount = await query.CountAsync();
                var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);

                var viewHistory = await query
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .Select(vh => new
                    {
                        Id = vh.Id,
                        ViewedAt = vh.ViewedAt,
                        Listing = new
                        {
                            Id = vh.Listing.Id,
                            Title = vh.Listing.Title,
                            City = vh.Listing.City,
                            Ward = vh.Listing.Ward,
                            RentPrice = vh.Listing.RentPrice,
                            Area = vh.Listing.Area,
                            Status = vh.Listing.Status,
                            CategoryName = vh.Listing.Category != null ? vh.Listing.Category.Name : null,
                            ThumbnailUrl = vh.Listing.ListingImages != null && vh.Listing.ListingImages.Any()
                                ? (vh.Listing.ListingImages.FirstOrDefault(img => img.IsPrimary) ?? vh.Listing.ListingImages.First()).ImageUrl
                                : (vh.Listing.ImageUrls != null && vh.Listing.ImageUrls.Length > 0
                                    ? vh.Listing.ImageUrls[0]
                                    : null),
                            CreatedAt = vh.Listing.CreatedAt
                        }
                    })
                    .ToListAsync();

                return Ok(new
                {
                    success = true,
                    data = viewHistory,
                    pagination = new
                    {
                        currentPage = page,
                        pageSize = pageSize,
                        totalCount = totalCount,
                        totalPages = totalPages
                    }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting view history");
                return StatusCode(500, new { success = false, message = "Lỗi khi lấy lịch sử xem tin" });
            }
        }

        /// <summary>
        /// Xóa một bản ghi lịch sử xem tin
        /// </summary>
        [HttpDelete("view-history/{id:guid}")]
        [Authorize]
        public async Task<ActionResult<object>> DeleteViewHistoryItem(Guid id)
        {
            try
            {
                var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(userIdClaim, out var userId))
                {
                    return Unauthorized(new { success = false, message = "Không thể xác định người dùng" });
                }

                var viewHistory = await _context.ViewHistories
                    .FirstOrDefaultAsync(vh => vh.Id == id && vh.UserId == userId);

                if (viewHistory == null)
                {
                    return NotFound(new { success = false, message = "Không tìm thấy bản ghi lịch sử" });
                }

                _context.ViewHistories.Remove(viewHistory);
                await _context.SaveChangesAsync();

                return Ok(new { success = true, message = "Đã xóa bản ghi lịch sử" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting view history item {Id}", id);
                return StatusCode(500, new { success = false, message = "Lỗi khi xóa bản ghi lịch sử" });
            }
        }

        /// <summary>
        /// Xóa toàn bộ lịch sử xem tin
        /// </summary>
        [HttpDelete("view-history")]
        [Authorize]
        public async Task<ActionResult<object>> ClearViewHistory()
        {
            try
            {
                var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(userIdClaim, out var userId))
                {
                    return Unauthorized(new { success = false, message = "Không thể xác định người dùng" });
                }

                var viewHistories = await _context.ViewHistories
                    .Where(vh => vh.UserId == userId)
                    .ToListAsync();

                if (viewHistories.Any())
                {
                    _context.ViewHistories.RemoveRange(viewHistories);
                    await _context.SaveChangesAsync();
                }

                return Ok(new { success = true, message = "Đã xóa toàn bộ lịch sử xem tin" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error clearing view history");
                return StatusCode(500, new { success = false, message = "Lỗi khi xóa lịch sử xem tin" });
            }
        }

        /// <summary>
        /// Lấy lịch sử đánh giá của người dùng hiện tại (các đánh giá đã viết)
        /// </summary>
        [HttpGet("my-reviews")]
        [Authorize]
        public async Task<ActionResult<object>> GetMyReviews(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20)
        {
            try
            {
                var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(userIdClaim, out var userId))
                {
                    return Unauthorized(new { success = false, message = "Không thể xác định người dùng" });
                }

                // Limit pageSize
                if (pageSize > 50) pageSize = 50;
                if (pageSize < 1) pageSize = 20;
                if (page < 1) page = 1;

                var query = _context.Reviews
                    .Where(r => r.ReviewerId == userId)
                    .Include(r => r.Listing)
                        .ThenInclude(l => l!.Category)
                    .Include(r => r.Listing)
                        .ThenInclude(l => l!.ListingImages)
                    .Where(r => r.Listing != null && r.Listing.DeletedAt == null)
                    .OrderByDescending(r => r.CreatedAt);

                var totalCount = await query.CountAsync();
                var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);

                var reviews = await query
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .Select(r => new
                    {
                        Id = r.Id,
                        Rating = r.Rating,
                        Comment = r.Comment,
                        CreatedAt = r.CreatedAt,
                        Listing = r.Listing != null ? new
                        {
                            Id = r.Listing.Id,
                            Title = r.Listing.Title,
                            City = r.Listing.City,
                            Ward = r.Listing.Ward,
                            RentPrice = r.Listing.RentPrice,
                            Area = r.Listing.Area,
                            Status = r.Listing.Status,
                            CategoryName = r.Listing.Category != null ? r.Listing.Category.Name : null,
                            ThumbnailUrl = r.Listing.ListingImages != null && r.Listing.ListingImages.Any()
                                ? (r.Listing.ListingImages.FirstOrDefault(img => img.IsPrimary) ?? r.Listing.ListingImages.First()).ImageUrl
                                : (r.Listing.ImageUrls != null && r.Listing.ImageUrls.Length > 0
                                    ? r.Listing.ImageUrls[0]
                                    : null)
                        } : null
                    })
                    .ToListAsync();

                return Ok(new
                {
                    success = true,
                    data = reviews,
                    pagination = new
                    {
                        currentPage = page,
                        pageSize = pageSize,
                        totalCount = totalCount,
                        totalPages = totalPages
                    }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting my reviews");
                return StatusCode(500, new { success = false, message = "Lỗi khi lấy lịch sử đánh giá" });
            }
        }

        /// <summary>
        /// Xóa một đánh giá của người dùng
        /// </summary>
        [HttpDelete("my-reviews/{id:guid}")]
        [Authorize]
        public async Task<ActionResult<object>> DeleteMyReview(Guid id)
        {
            try
            {
                var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(userIdClaim, out var userId))
                {
                    return Unauthorized(new { success = false, message = "Không thể xác định người dùng" });
                }

                var review = await _context.Reviews
                    .FirstOrDefaultAsync(r => r.Id == id && r.ReviewerId == userId);

                if (review == null)
                {
                    return NotFound(new { success = false, message = "Không tìm thấy đánh giá" });
                }

                _context.Reviews.Remove(review);
                await _context.SaveChangesAsync();

                return Ok(new { success = true, message = "Đã xóa đánh giá" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting review {Id}", id);
                return StatusCode(500, new { success = false, message = "Lỗi khi xóa đánh giá" });
            }
        }

        /// <summary>
        /// Cập nhật đánh giá của người dùng
        /// </summary>
        [HttpPut("my-reviews/{id:guid}")]
        [Authorize]
        public async Task<ActionResult<object>> UpdateMyReview(
            Guid id,
            [FromBody] UpdateReviewRequest request)
        {
            try
            {
                var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(userIdClaim, out var userId))
                {
                    return Unauthorized(new { success = false, message = "Không thể xác định người dùng" });
                }

                var review = await _context.Reviews
                    .FirstOrDefaultAsync(r => r.Id == id && r.ReviewerId == userId);

                if (review == null)
                {
                    return NotFound(new { success = false, message = "Không tìm thấy đánh giá" });
                }

                // Validate rating
                if (request.Rating.HasValue)
                {
                    if (request.Rating < 1 || request.Rating > 5)
                    {
                        return BadRequest(new { success = false, message = "Đánh giá phải từ 1 đến 5 sao" });
                    }
                    review.Rating = request.Rating.Value;
                }

                if (request.Comment != null)
                {
                    review.Comment = request.Comment;
                }

                await _context.SaveChangesAsync();

                return Ok(new
                {
                    success = true,
                    message = "Đã cập nhật đánh giá",
                    data = new
                    {
                        Id = review.Id,
                        Rating = review.Rating,
                        Comment = review.Comment,
                        CreatedAt = review.CreatedAt
                    }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating review {Id}", id);
                return StatusCode(500, new { success = false, message = "Lỗi khi cập nhật đánh giá" });
            }
        }

        /// <summary>
        /// Report a listing
        /// </summary>
        [HttpPost("{id:guid}/report")]
        [Authorize]
        public async Task<ActionResult<object>> ReportListing(
            Guid id,
            [FromBody] DTOs.CreateListingReportRequest request)
        {
            try
            {
                var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(userIdClaim, out var currentUserId))
                {
                    return Unauthorized(new { success = false, message = "Không thể xác định người dùng" });
                }

                if (string.IsNullOrWhiteSpace(request.ReasonType))
                {
                    return BadRequest(new { success = false, message = "Vui lòng chọn lý do báo cáo" });
                }

                // Validate listing
                var listing = await _context.Listings.FirstOrDefaultAsync(l => l.Id == id && l.DeletedAt == null);
                if (listing == null)
                {
                    return NotFound(new { success = false, message = "Không tìm thấy bài đăng" });
                }

                // Prevent users from reporting their own listings
                if (listing.UserId.HasValue && listing.UserId.Value == currentUserId)
                {
                    return BadRequest(new { success = false, message = "Bạn không thể báo cáo bài đăng của chính mình" });
                }

                // Normalize reason keys (accept client-side values)
                var normalizedReason = request.ReasonType.Trim();

                // Create report record first to have Id for organized uploads
                var report = new Models.ListingReport
                {
                    Id = Guid.NewGuid(),
                    ListingId = listing.Id,
                    ReporterId = currentUserId,
                    ReportedUserId = listing.UserId,
                    ReasonType = normalizedReason,
                    ReasonText = request.ReasonText?.Trim(),
                    ReporterPhone = request.Phone?.Trim() ?? string.Empty,
                    ReporterEmail = request.Email?.Trim() ?? string.Empty,
                    Status = "pending",
                };

                // Listing reports no longer accept images. Keep Images column removed.
                // If future support is needed, re-introduce image upload handling here.
                // Nothing to do for images.
                report.CreatedAt = DateTime.UtcNow;

                _context.ListingReports.Add(report);
                await _context.SaveChangesAsync();

                // NOTE: Không gửi thông báo cho chủ bài đăng khi bị báo cáo
                // Chỉ gửi thông báo khi admin xác nhận vi phạm và xử lý trong AdminController

                _logger.LogInformation("User {ReporterId} reported listing {ListingId} with report {ReportId}", currentUserId, listing.Id, report.Id);

                return Ok(new { success = true, message = "Đã gửi báo cáo thành công. Chúng tôi sẽ xem xét trong thời gian sớm nhất.", reportId = report.Id });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error reporting listing {ListingId}", id);
                return StatusCode(500, new { success = false, message = "Có lỗi xảy ra khi gửi báo cáo" });
            }
        }

        /// <summary>
        /// Đăng lại bài viết đã hết hạn (miễn phí, cần duyệt lại)
        /// </summary>
        [HttpPost("{id:guid}/republish")]
        [Authorize]
        public async Task<ActionResult<object>> RepublishListing(Guid id)
        {
            try
            {
                var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(userIdClaim, out var currentUserId))
                {
                    return Unauthorized(new { success = false, message = "Không thể xác định người dùng" });
                }

                var listing = await _context.Listings
                    .FirstOrDefaultAsync(l => l.Id == id && l.DeletedAt == null);

                if (listing == null)
                {
                    return NotFound(new { success = false, message = "Không tìm thấy bài đăng" });
                }

                // Chỉ chủ sở hữu mới được đăng lại
                if (listing.UserId != currentUserId)
                {
                    return Forbid();
                }

                // Chỉ được đăng lại nếu đã hết hạn
                if (listing.Status != "expired")
                {
                    return BadRequest(new { success = false, message = "Chỉ có thể đăng lại bài viết đã hết hạn" });
                }

                // Kiểm tra giới hạn bài đăng
                var (canPost, reason) = await _vipService.CanCreateListingAsync(currentUserId);
                if (!canPost)
                {
                    return BadRequest(new { success = false, message = reason ?? "Bạn đã đạt giới hạn bài đăng trong tháng" });
                }

                // Cập nhật listing
                listing.Status = "pending"; // Cần duyệt lại
                listing.ExpiresAt = DateTime.UtcNow.AddDays(30); // Gia hạn thêm 30 ngày
                listing.UpdatedAt = DateTime.UtcNow;

                await _context.SaveChangesAsync();

                _logger.LogInformation("User {UserId} republished listing {ListingId}", currentUserId, id);

                return Ok(new { 
                    success = true, 
                    message = "Đã đăng lại bài viết. Bài viết đang chờ duyệt.",
                    expiresAt = listing.ExpiresAt
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error republishing listing {ListingId}", id);
                return StatusCode(500, new { success = false, message = "Có lỗi xảy ra khi đăng lại bài viết" });
            }
        }

        [HttpGet]
        public async Task<ActionResult<IEnumerable<ListingDto>>> GetListings(
            [FromQuery] int? categoryId = null,
            [FromQuery] string? city = null,
            [FromQuery] string? ward = null,
            [FromQuery] string? status = null,
            [FromQuery] string? sortBy = null,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 10)
        {
            try
            {
                var query = _context.Listings
                    .Include(l => l.Category)
                    .Include(l => l.User)
                        .ThenInclude(u => u.Profile)
                    .Where(l => l.DeletedAt == null) // Exclude soft deleted listings
                    .AsQueryable();

                // If status is not specified, only show 'published' listings for public homepage
                if (!string.IsNullOrEmpty(status))
                {
                    query = query.Where(l => l.Status == status);
                }
                else
                {
                    // Default: only show published listings
                    query = query.Where(l => l.Status == "published");
                }

                if (categoryId.HasValue)
                    query = query.Where(l => l.CategoryId == categoryId.Value);

                if (!string.IsNullOrEmpty(city))
                    query = query.Where(l => l.City.Contains(city));

                if (!string.IsNullOrEmpty(ward))
                    query = query.Where(l => l.Ward.Contains(ward));

                var totalCount = await query.CountAsync();

                // Apply sorting based on sortBy parameter
                IOrderedQueryable<Listing> orderedQuery;
                switch (sortBy)
                {
                    case "price-asc":
                        orderedQuery = query.OrderBy(l => l.RentPrice);
                        break;
                    case "price-desc":
                        orderedQuery = query.OrderByDescending(l => l.RentPrice);
                        break;
                    case "area-asc":
                        orderedQuery = query.OrderBy(l => l.Area);
                        break;
                    case "area-desc":
                        orderedQuery = query.OrderByDescending(l => l.Area);
                        break;
                    case "newest":
                    default:
                        // Default: VIP first, then by creation date
                        orderedQuery = query
                            .OrderByDescending(l => l.PriorityLevel)
                            .ThenByDescending(l => l.CreatedAt);
                        break;
                }

                var listings = await orderedQuery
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
                        Ward = l.Ward,
                        Street = l.Street,
                        StreetNumber = l.StreetNumber,
                        Area = l.Area,
                        RentPrice = l.RentPrice,
                        Deposit = l.Deposit,
                        ImageUrls = l.ImageUrls,
                        Status = l.Status,
                        HiddenReason = l.HiddenReason, // Include hidden reason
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

        [HttpGet("my-listings")]
        [Authorize]
        public async Task<ActionResult<IEnumerable<object>>> GetMyListings()
        {
            try
            {
                _logger.LogInformation("=== GetMyListings endpoint called ===");
                _logger.LogInformation("User.Identity.IsAuthenticated: {IsAuthenticated}", User.Identity?.IsAuthenticated);
                _logger.LogInformation("User.Claims count: {Count}", User.Claims.Count());
                
                foreach (var claim in User.Claims)
                {
                    _logger.LogInformation("Claim: {Type} = {Value}", claim.Type, claim.Value);
                }
                
                // Get user ID from claims
                var userIdString = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                
                _logger.LogInformation("GetMyListings called. UserId claim: {UserId}", userIdString ?? "NULL");

                if (string.IsNullOrEmpty(userIdString))
                {
                    _logger.LogWarning("GetMyListings: User ID claim is null or empty");
                    return BadRequest(new { message = "User ID không tìm thấy trong token" });
                }

                if (!Guid.TryParse(userIdString, out var userId))
                {
                    _logger.LogWarning("GetMyListings: Cannot parse user ID '{UserId}' to Guid", userIdString);
                    return BadRequest(new { message = $"User ID không hợp lệ: {userIdString}" });
                }

                _logger.LogInformation("Fetching listings for user {UserId}", userId);

                var listings = await _context.Listings
                    .Include(l => l.Category)
                    .Include(l => l.ListingImages)
                    .Where(l => l.UserId == userId && l.DeletedAt == null) // Exclude soft deleted
                    .OrderByDescending(l => l.CreatedAt)
                    .Select(l => new
                    {
                        id = l.Id,
                        title = l.Title,
                        categoryName = l.Category != null ? l.Category.Name : null,
                        city = l.City,
                        ward = l.Ward,
                        rentPrice = l.RentPrice,
                        imageUrls = l.ListingImages.Select(img => img.ImageUrl).ToList(),
                        status = l.Status,
                        hiddenReason = l.HiddenReason,
                        createdAt = l.CreatedAt,
                        updatedAt = l.UpdatedAt
                    })
                    .ToListAsync();

                _logger.LogInformation("Found {Count} listings for user {UserId}", listings.Count, userId);

                return Ok(listings);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting my listings");
                return StatusCode(500, new { message = "Lỗi khi lấy danh sách tin đăng", error = ex.Message });
            }
        }

        [HttpPut("{id}")]
        [Authorize]
        public async Task<ActionResult> UpdateListing(Guid id, [FromBody] UpdateListingRequest request)
        {
            try
            {
                var userIdString = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (string.IsNullOrEmpty(userIdString) || !Guid.TryParse(userIdString, out var userId))
                {
                    return Unauthorized(new { message = "Không xác định được người dùng" });
                }

                var listing = await _context.Listings
                    .Include(l => l.ListingImages)
                    .FirstOrDefaultAsync(l => l.Id == id);

                if (listing == null)
                {
                    return NotFound(new { message = "Không tìm thấy tin đăng" });
                }

                // Check ownership
                if (listing.UserId != userId)
                {
                    return Forbid();
                }

                // Tự động cập nhật tọa độ nếu địa chỉ thay đổi
                bool addressChanged = listing.City != request.City || 
                                     listing.Ward != request.Ward || 
                                     listing.Street != request.Street;

                if (addressChanged)
                {
                    var fullAddress = $"{request.Street}, {request.Ward}, {request.City}, Vietnam";
                    _logger.LogInformation("Address changed, re-geocoding: {Address}", fullAddress);
                    
                    var (lat, lng) = await _geocodingService.GetCoordinatesAsync(fullAddress);
                    if (lat.HasValue && lng.HasValue)
                    {
                        listing.Latitude = lat;
                        listing.Longitude = lng;
                        _logger.LogInformation("Updated coordinates: ({Lat}, {Lng})", lat, lng);
                    }
                }

                // Update listing properties
                listing.CategoryId = request.CategoryId;
                listing.Title = request.Title;
                listing.Description = request.Description;
                listing.City = request.City;
                listing.Ward = request.Ward;
                listing.Street = request.Street;
                listing.StreetNumber = request.StreetNumber;
                listing.Area = request.Area;
                listing.RentPrice = request.RentPrice;
                listing.Deposit = request.Deposit;
                listing.UpdatedAt = DateTime.UtcNow;

                // If images are provided, update them
                if (request.ImageUrls != null && request.ImageUrls.Length > 0)
                {
                    // Detect deleted images (old images not in new list)
                    var oldImageUrls = listing.ImageUrls ?? Array.Empty<string>();
                    var newImageUrls = request.ImageUrls;
                    var deletedImageUrls = oldImageUrls.Except(newImageUrls).ToArray();

                    // Delete orphaned images from Cloudinary (async, non-blocking)
                    if (deletedImageUrls.Length > 0)
                    {
                        _logger.LogInformation("Deleting {Count} orphaned images for listing {Id}", 
                            deletedImageUrls.Length, id);

                        foreach (var imageUrl in deletedImageUrls)
                        {
                            try
                            {
                                var deleted = await _cloudinaryService.DeleteImageByUrlAsync(imageUrl);
                                if (deleted)
                                {
                                    _logger.LogInformation("Successfully deleted image: {Url}", imageUrl);
                                }
                                else
                                {
                                    _logger.LogWarning("Failed to delete image: {Url}", imageUrl);
                                }
                            }
                            catch (Exception ex)
                            {
                                // Log but don't fail the update if image deletion fails
                                _logger.LogError(ex, "Error deleting image {Url}, continuing with update", imageUrl);
                            }
                        }
                    }

                    // Update listing images array
                    listing.ImageUrls = request.ImageUrls;

                    // Remove old ListingImages entries
                    if (listing.ListingImages.Any())
                    {
                        _context.ListingImages.RemoveRange(listing.ListingImages);
                        // Save to clear tracking for removed entities
                        await _context.SaveChangesAsync();
                    }

                    // Add new images
                    foreach (var (imageUrl, index) in request.ImageUrls.Select((url, idx) => (url, idx)))
                    {
                        _context.ListingImages.Add(new ListingImage
                        {
                            Id = Guid.NewGuid(),
                            ListingId = listing.Id,
                            ImageUrl = imageUrl,
                            IsPrimary = index == 0
                        });
                    }
                }

                // Auto-change status to pending when:
                // 1. Rejected listing is updated (resubmit for approval)
                // 2. Draft listing is updated (publish draft)
                // 3. Hidden listing is updated (resubmit after violation fix)
                if (listing.Status == "rejected" || listing.Status == "draft" || listing.Status == "hidden")
                {
                    var oldStatus = listing.Status;
                    listing.Status = "pending";
                    
                    // Clear hidden reason when resubmitting
                    if (oldStatus == "hidden")
                    {
                        listing.HiddenReason = null;
                    }
                    
                    _logger.LogInformation("Auto-changed listing {Id} status from {OldStatus} to pending", 
                        listing.Id, oldStatus);
                }

                await _context.SaveChangesAsync();

                return Ok(new
                {
                    success = true,
                    message = "Cập nhật tin đăng thành công",
                    listingId = listing.Id
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating listing {Id}", id);
                return StatusCode(500, new { message = "Lỗi khi cập nhật tin đăng" });
            }
        }

        /// <summary>
        /// Lấy danh sách bài đăng công khai của một user cụ thể
        /// </summary>
        [HttpGet("user/{userId}")]
        public async Task<ActionResult<IEnumerable<object>>> GetUserListings(Guid userId)
        {
            try
            {
                var listings = await _context.Listings
                    .Include(l => l.Category)
                    .Where(l => l.UserId == userId 
                        && l.DeletedAt == null 
                        && (l.Status == "published" || l.Status == "Available" || l.Status == "Rented"))
                    .OrderByDescending(l => l.PriorityLevel)
                    .ThenByDescending(l => l.CreatedAt)
                    .Select(l => new
                    {
                        id = l.Id,
                        title = l.Title,
                        description = l.Description,
                        city = l.City,
                        ward = l.Ward,
                        street = l.Street,
                        rentPrice = l.RentPrice,
                        area = l.Area,
                        status = l.Status,
                        thumbnailUrl = l.ImageUrls != null && l.ImageUrls.Length > 0 ? l.ImageUrls[0] : null,
                        createdAt = l.CreatedAt,
                        isPriority = l.PriorityLevel > 0
                    })
                    .ToListAsync();

                return Ok(listings);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting listings for user {UserId}", userId);
                return StatusCode(500, new { message = "Lỗi khi lấy danh sách bài đăng" });
            }
        }

        [HttpGet("nearby")]
        public async Task<ActionResult<IEnumerable<object>>> GetNearbyListings(
            [FromQuery] double latitude,
            [FromQuery] double longitude,
            [FromQuery] double radius = 5.0,
            [FromQuery] decimal? priceMin = null,
            [FromQuery] decimal? priceMax = null,
            [FromQuery] bool onlyPriority = false)
        {
            try
            {
                // Haversine formula to calculate distance in kilometers
                var listings = await _context.Listings
                    .Where(l => l.DeletedAt == null 
                        && (l.Status == "published" || l.Status == "Available")
                        && l.Latitude.HasValue 
                        && l.Longitude.HasValue)
                    .ToListAsync();

                var nearbyListings = listings
                    .Select(l => new
                    {
                        listing = l,
                        distance = CalculateDistance(latitude, longitude, (double)l.Latitude!.Value, (double)l.Longitude!.Value)
                    })
                    .Where(x => x.distance <= radius)
                    .Where(x => !priceMin.HasValue || x.listing.RentPrice >= priceMin.Value)
                    .Where(x => !priceMax.HasValue || x.listing.RentPrice <= priceMax.Value)
                    .Where(x => !onlyPriority || x.listing.PriorityLevel > 0)
                    .OrderBy(x => x.distance)
                    .Select(x => new
                    {
                        id = x.listing.Id,
                        title = x.listing.Title,
                        rentPrice = x.listing.RentPrice,
                        area = x.listing.Area,
                        city = x.listing.City,
                        ward = x.listing.Ward,
                        street = x.listing.Street,
                        latitude = x.listing.Latitude,
                        longitude = x.listing.Longitude,
                        thumbnailUrl = x.listing.ImageUrls != null && x.listing.ImageUrls.Length > 0 
                            ? x.listing.ImageUrls[0] 
                            : null,
                        isPriority = x.listing.PriorityLevel > 0,
                        distance = Math.Round(x.distance, 2)
                    })
                    .ToList();

                _logger.LogInformation("Found {Count} listings within {Radius}km of ({Lat}, {Lng})", 
                    nearbyListings.Count, radius, latitude, longitude);

                return Ok(nearbyListings);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting nearby listings");
                return StatusCode(500, new { message = "Lỗi khi lấy danh sách phòng trọ gần bạn" });
            }
        }

        private double CalculateDistance(double lat1, double lon1, double lat2, double lon2)
        {
            // Haversine formula
            const double R = 6371; // Earth's radius in kilometers
            var dLat = ToRadians(lat2 - lat1);
            var dLon = ToRadians(lon2 - lon1);

            var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                    Math.Cos(ToRadians(lat1)) * Math.Cos(ToRadians(lat2)) *
                    Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

            var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
            return R * c;
        }

        private double ToRadians(double degrees)
        {
            return degrees * Math.PI / 180;
        }

        [HttpDelete("{id}")]
        [Authorize]
        public async Task<ActionResult> DeleteMyListing(Guid id)
        {
            try
            {
                var userIdString = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (string.IsNullOrEmpty(userIdString) || !Guid.TryParse(userIdString, out var userId))
                {
                    return Unauthorized(new { message = "Không xác định được người dùng" });
                }

                // Don't include ListingImages to avoid tracking conflicts
                var listing = await _context.Listings
                    .FirstOrDefaultAsync(l => l.Id == id && l.DeletedAt == null);

                if (listing == null)
                {
                    return NotFound(new { message = "Không tìm thấy tin đăng hoặc đã bị xóa" });
                }

                // Check ownership
                if (listing.UserId != userId)
                {
                    _logger.LogWarning("User {UserId} attempted to delete listing {ListingId} owned by {OwnerId}", 
                        userId, id, listing.UserId);
                    return Forbid();
                }

                // Soft delete - just set DeletedAt timestamp
                // Note: Don't change Status as 'deleted' is not in the CHECK constraint
                listing.DeletedAt = DateTime.UtcNow;
                listing.UpdatedAt = DateTime.UtcNow;

                await _context.SaveChangesAsync();

                _logger.LogInformation("Listing {Id} soft deleted by user {UserId}", id, userId);

                return Ok(new { success = true, message = "Xóa tin đăng thành công" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting listing {Id}: {Message}", id, ex.Message);
                return StatusCode(500, new { message = "Lỗi khi xóa tin đăng", detail = ex.Message });
            }
        }
    }
}
