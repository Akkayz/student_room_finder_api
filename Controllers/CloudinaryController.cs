using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using student_room_finder_api.Services;
using System.Security.Claims;

namespace student_room_finder_api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class CloudinaryController : ControllerBase
    {
        private readonly ICloudinaryService _cloudinaryService;
        private readonly ILogger<CloudinaryController> _logger;

        public CloudinaryController(ICloudinaryService cloudinaryService, ILogger<CloudinaryController> logger)
        {
            _cloudinaryService = cloudinaryService;
            _logger = logger;
        }

        [HttpPost("upload")]
        public async Task<ActionResult> UploadImage([FromForm] IFormFile image, [FromForm] string? listingId = null)
        {
            try
            {
                if (image == null || image.Length == 0)
                {
                    return BadRequest(new { message = "Không có file được tải lên" });
                }

                // Validate file type
                var allowedTypes = new[] { "image/jpeg", "image/jpg", "image/png", "image/webp" };
                if (!allowedTypes.Contains(image.ContentType.ToLower()))
                {
                    return BadRequest(new { message = "Chỉ hỗ trợ file hình ảnh (JPG, PNG, WebP)" });
                }

                // Validate file size (10MB max)
                if (image.Length > 10 * 1024 * 1024)
                {
                    return BadRequest(new { message = "Kích thước file không được vượt quá 10MB" });
                }

                var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(userIdClaim, out var userId))
                {
                    return Unauthorized(new { message = "Không thể xác định người dùng" });
                }

                // Build folder path: listings/user-{userId}/{listingId}
                string folderPath;
                if (!string.IsNullOrEmpty(listingId) && Guid.TryParse(listingId, out var parsedListingId))
                {
                    // Organized by listing: listings/user-{userId}/{listingId}
                    folderPath = $"listings/user-{userId}/{parsedListingId}";
                    _logger.LogInformation("Uploading image to organized folder: {Folder}", folderPath);
                }
                else
                {
                    // Fallback for temp uploads (backward compatibility)
                    folderPath = $"listings/user-{userId}";
                    _logger.LogWarning("No listingId provided, using fallback folder: {Folder}", folderPath);
                }

                using var stream = image.OpenReadStream();
                var result = await _cloudinaryService.UploadImageAsync(
                    stream, 
                    image.FileName, 
                    folderPath,
                    width: 1200,
                    height: 800,
                    crop: "limit"
                );

                var response = new
                {
                    success = true,
                    message = "Upload hình ảnh thành công",
                    publicId = result.PublicId,
                    secureUrl = result.SecureUrl.ToString(),
                    width = result.Width,
                    height = result.Height,
                    format = result.Format,
                    size = result.Bytes,
                    originalFileName = image.FileName
                };

                return Ok(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error uploading image to Cloudinary");
                return StatusCode(500, new { message = "Lỗi khi upload hình ảnh" });
            }
        }
    }
}

