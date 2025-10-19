using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using student_room_finder_api.Services;
using System.Security.Claims;

namespace student_room_finder_api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class UploadController : ControllerBase
    {
        private readonly ICloudinaryService _cloudinaryService;
        private readonly ILogger<UploadController> _logger;

        public UploadController(ICloudinaryService cloudinaryService, ILogger<UploadController> logger)
        {
            _cloudinaryService = cloudinaryService;
            _logger = logger;
        }

        [HttpPost("avatar")]
        public async Task<ActionResult> UploadAvatar(IFormFile file)
        {
            try
            {
                if (file == null || file.Length == 0)
                {
                    return BadRequest(new { message = "Không có file được tải lên" });
                }

                // Validate file type
                var allowedTypes = new[] { "image/jpeg", "image/jpg", "image/png", "image/webp" };
                if (!allowedTypes.Contains(file.ContentType.ToLower()))
                {
                    return BadRequest(new { message = "Chỉ hỗ trợ file hình ảnh (JPG, PNG, WebP)" });
                }

                // Validate file size (5MB max for avatar)
                if (file.Length > 5 * 1024 * 1024)
                {
                    return BadRequest(new { message = "Kích thước file không được vượt quá 5MB" });
                }

                var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(userIdClaim, out var userId))
                {
                    return Unauthorized(new { message = "Không thể xác định người dùng" });
                }

                using var stream = file.OpenReadStream();
                // Avatar: 500x500, crop fill (square)
                var result = await _cloudinaryService.UploadImageAsync(
                    stream, 
                    file.FileName, 
                    $"avatars/user-{userId}",
                    width: 500,
                    height: 500,
                    crop: "fill"
                );

                var response = new
                {
                    success = true,
                    message = "Upload avatar thành công",
                    data = new
                    {
                        publicId = result.PublicId,
                        secureUrl = result.SecureUrl.ToString(),
                        width = result.Width,
                        height = result.Height,
                        format = result.Format,
                        size = result.Bytes,
                        originalFileName = file.FileName
                    }
                };

                return Ok(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error uploading avatar");
                return StatusCode(500, new { message = "Lỗi khi upload avatar" });
            }
        }

        [HttpPost("image")]
        public async Task<ActionResult> UploadImage(IFormFile file)
        {
            try
            {
                if (file == null || file.Length == 0)
                {
                    return BadRequest(new { message = "Không có file được tải lên" });
                }

                // Validate file type
                var allowedTypes = new[] { "image/jpeg", "image/jpg", "image/png", "image/webp" };
                if (!allowedTypes.Contains(file.ContentType.ToLower()))
                {
                    return BadRequest(new { message = "Chỉ hỗ trợ file hình ảnh (JPG, PNG, WebP)" });
                }

                // Validate file size (10MB max)
                if (file.Length > 10 * 1024 * 1024)
                {
                    return BadRequest(new { message = "Kích thước file không được vượt quá 10MB" });
                }

                var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(userIdClaim, out var userId))
                {
                    return Unauthorized(new { message = "Không thể xác định người dùng" });
                }

                using var stream = file.OpenReadStream();
                var result = await _cloudinaryService.UploadImageAsync(stream, file.FileName, $"listings/user-{userId}");

                var response = new
                {
                    success = true,
                    message = "Upload hình ảnh thành công",
                    data = new
                    {
                        publicId = result.PublicId,
                        secureUrl = result.SecureUrl.ToString(),
                        width = result.Width,
                        height = result.Height,
                        format = result.Format,
                        size = result.Bytes,
                        originalFileName = file.FileName
                    }
                };

                return Ok(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error uploading image");
                return StatusCode(500, new { message = "Lỗi khi upload hình ảnh" });
            }
        }

        [HttpPost("images")]
        public async Task<ActionResult> UploadMultipleImages(IFormFileCollection files)
        {
            try
            {
                if (files == null || files.Count == 0)
                {
                    return BadRequest(new { message = "Không có file nào được tải lên" });
                }

                if (files.Count > 10)
                {
                    return BadRequest(new { message = "Không được upload quá 10 hình ảnh cùng lúc" });
                }

                var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(userIdClaim, out var userId))
                {
                    return Unauthorized(new { message = "Không thể xác định người dùng" });
                }

                var uploadResults = new List<object>();
                var errors = new List<string>();

                foreach (var file in files)
                {
                    try
                    {
                        // Validate file type
                        var allowedTypes = new[] { "image/jpeg", "image/jpg", "image/png", "image/webp" };
                        if (!allowedTypes.Contains(file.ContentType.ToLower()))
                        {
                            errors.Add($"File {file.FileName}: Chỉ hỗ trợ hình ảnh (JPG, PNG, WebP)");
                            continue;
                        }

                        // Validate file size (10MB max)
                        if (file.Length > 10 * 1024 * 1024)
                        {
                            errors.Add($"File {file.FileName}: Kích thước không được vượt quá 10MB");
                            continue;
                        }

                        using var stream = file.OpenReadStream();
                        var result = await _cloudinaryService.UploadImageAsync(stream, file.FileName, $"listings/user-{userId}");

                        uploadResults.Add(new
                        {
                            publicId = result.PublicId,
                            secureUrl = result.SecureUrl.ToString(),
                            width = result.Width,
                            height = result.Height,
                            format = result.Format,
                            size = result.Bytes,
                            originalFileName = file.FileName
                        });
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error uploading file: {FileName}", file.FileName);
                        errors.Add($"File {file.FileName}: Lỗi upload");
                    }
                }

                var response = new
                {
                    success = uploadResults.Count > 0,
                    message = uploadResults.Count > 0 ? 
                        $"Upload thành công {uploadResults.Count}/{files.Count} hình ảnh" : 
                        "Không có hình ảnh nào được upload thành công",
                    data = uploadResults,
                    errors = errors
                };

                return Ok(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error uploading multiple images");
                return StatusCode(500, new { message = "Lỗi khi upload hình ảnh" });
            }
        }

        [HttpDelete("image/{publicId}")]
        public async Task<ActionResult> DeleteImage(string publicId)
        {
            try
            {
                var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(userIdClaim, out var userId))
                {
                    return Unauthorized(new { message = "Không thể xác định người dùng" });
                }

                // Verify that the image belongs to the user
                if (!publicId.StartsWith($"listings/user-{userId}"))
                {
                    return Forbid("Bạn không có quyền xóa hình ảnh này");
                }

                var result = await _cloudinaryService.DeleteImageAsync(publicId);

                var response = new
                {
                    success = result.StatusCode == System.Net.HttpStatusCode.OK,
                    message = result.StatusCode == System.Net.HttpStatusCode.OK ? "Xóa hình ảnh thành công" : "Không thể xóa hình ảnh",
                    data = new { publicId, statusCode = result.StatusCode }
                };

                return Ok(response);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting image: {PublicId}", publicId);
                return StatusCode(500, new { message = "Lỗi khi xóa hình ảnh" });
            }
        }
    }
}
