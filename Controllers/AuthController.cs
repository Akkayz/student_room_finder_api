using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using student_room_finder_api.DTOs;
using student_room_finder_api.Services;
using System.Security.Claims;

namespace student_room_finder_api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly ILogger<AuthController> _logger;

    public AuthController(IAuthService authService, ILogger<AuthController> logger)
    {
        _authService = authService;
        _logger = logger;
    }

    /// <summary>
    /// Đăng ký tài khoản mới
    /// </summary>
    /// <param name="request">Thông tin đăng ký</param>
    /// <returns>Kết quả đăng ký</returns>
    [HttpPost("register")]
    public async Task<ActionResult<RegisterResponse>> Register([FromBody] RegisterRequest request)
    {
        try
        {
            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .ToList();

                return BadRequest(new RegisterResponse
                {
                    Success = false,
                    Message = "Dữ liệu không hợp lệ: " + string.Join(", ", errors)
                });
            }

            var result = await _authService.RegisterAsync(request);

            if (result.Success)
            {
                // Set HTTP-only cookie with JWT token
                SetAuthCookie(result.Token!);
                
                _logger.LogInformation("User registered successfully: {Username}", request.Username);
                
                // Don't return token in response body (it's in cookie now)
                return Ok(new RegisterResponse
                {
                    Success = result.Success,
                    Message = result.Message,
                    Token = null, // Remove token from response
                    User = result.User
                });
            }
            else
            {
                _logger.LogWarning("Registration failed for username: {Username}, Reason: {Message}", 
                    request.Username, result.Message);
                return BadRequest(result);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during registration for username: {Username}", request.Username);
            return StatusCode(500, new RegisterResponse
            {
                Success = false,
                Message = "Lỗi hệ thống, vui lòng thử lại sau"
            });
        }
    }

    /// <summary>
    /// Đăng nhập
    /// </summary>
    /// <param name="request">Thông tin đăng nhập</param>
    /// <returns>Kết quả đăng nhập</returns>
    [HttpPost("login")]
    public async Task<ActionResult<LoginResponse>> Login([FromBody] LoginRequest request)
    {
        try
        {
            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .ToList();

                return BadRequest(new LoginResponse
                {
                    Success = false,
                    Message = "Dữ liệu không hợp lệ: " + string.Join(", ", errors)
                });
            }

            var result = await _authService.LoginAsync(request);

            if (result.Success)
            {
                // Set HTTP-only cookie with JWT token
                SetAuthCookie(result.Token!);
                
                _logger.LogInformation("User logged in successfully: {Username}", request.Username);
                
                // Don't return token in response body (it's in cookie now)
                return Ok(new LoginResponse
                {
                    Success = result.Success,
                    Message = result.Message,
                    Token = null, // Remove token from response
                    User = result.User
                });
            }
            else
            {
                _logger.LogWarning("Login failed for username: {Username}, Reason: {Message}", 
                    request.Username, result.Message);
                return Unauthorized(result);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during login for username: {Username}", request.Username);
            return StatusCode(500, new LoginResponse
            {
                Success = false,
                Message = "Lỗi hệ thống, vui lòng thử lại sau"
            });
        }
    }

    /// <summary>
    /// Kiểm tra tên đăng nhập có tồn tại không
    /// </summary>
    /// <param name="username">Tên đăng nhập cần kiểm tra</param>
    /// <returns>Kết quả kiểm tra</returns>
    [HttpGet("check-username/{username}")]
    public async Task<ActionResult<object>> CheckUsername(string username)
    {
        try
        {
            // This would need to be implemented in the service
            // For now, return a simple response
            return Ok(new { available = true, message = "Tên đăng nhập có thể sử dụng" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking username: {Username}", username);
            return StatusCode(500, new { available = false, message = "Lỗi hệ thống" });
        }
    }

    /// <summary>
    /// Lấy thông tin profile của user hiện tại
    /// </summary>
    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult> GetCurrentUser()
    {
        try
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdClaim, out var userId))
            {
                return Unauthorized(new { success = false, message = "Không thể xác định người dùng" });
            }

            var user = await _authService.GetUserWithRolesAsync(userId);
            if (user == null)
            {
                return NotFound(new { success = false, message = "Không tìm thấy thông tin người dùng" });
            }

            return Ok(new { success = true, user });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting current user");
            return StatusCode(500, new { success = false, message = "Lỗi hệ thống" });
        }
    }

    /// <summary>
    /// Cập nhật thông tin profile
    /// </summary>
    [HttpPut("profile")]
    [Authorize]
    public async Task<ActionResult> UpdateProfile([FromBody] UpdateProfileRequest request)
    {
        try
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdClaim, out var userId))
            {
                return Unauthorized(new { success = false, message = "Không thể xác định người dùng" });
            }

            var result = await _authService.UpdateProfileAsync(userId, request);
            
            if (result.Success)
            {
                _logger.LogInformation("Profile updated successfully for user: {UserId}", userId);
                return Ok(result);
            }
            else
            {
                _logger.LogWarning("Profile update failed for user: {UserId}, Reason: {Message}", 
                    userId, result.Message);
                return BadRequest(result);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating profile");
            return StatusCode(500, new { success = false, message = "Lỗi hệ thống" });
        }
    }

    /// <summary>
    /// Cập nhật avatar URL
    /// </summary>
    [HttpPut("profile/avatar")]
    [Authorize]
    public async Task<ActionResult> UpdateAvatar([FromBody] UpdateAvatarRequest request)
    {
        try
        {
            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (!Guid.TryParse(userIdClaim, out var userId))
            {
                return Unauthorized(new { success = false, message = "Không thể xác định người dùng" });
            }

            var result = await _authService.UpdateAvatarAsync(userId, request.AvatarUrl);
            
            if (result.Success)
            {
                _logger.LogInformation("Avatar updated successfully for user: {UserId}", userId);
                return Ok(result);
            }
            else
            {
                _logger.LogWarning("Avatar update failed for user: {UserId}, Reason: {Message}", 
                    userId, result.Message);
                return BadRequest(result);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating avatar");
            return StatusCode(500, new { success = false, message = "Lỗi hệ thống" });
        }
    }

    /// <summary>
    /// Đăng xuất - Clear cookie
    /// </summary>
    [HttpPost("logout")]
    public ActionResult Logout()
    {
        try
        {
            // Clear auth cookie
            Response.Cookies.Delete("auth_token");
            
            _logger.LogInformation("User logged out successfully");
            
            return Ok(new { success = true, message = "Đăng xuất thành công" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during logout");
            return StatusCode(500, new { success = false, message = "Lỗi hệ thống" });
        }
    }

    /// <summary>
    /// Helper method to set HTTP-only authentication cookie
    /// </summary>
    private void SetAuthCookie(string token)
    {
        var cookieOptions = new CookieOptions
        {
            HttpOnly = true,  // Cannot be accessed by JavaScript (XSS protection)
            Secure = false,   // Set to true in production with HTTPS
            SameSite = SameSiteMode.Lax, // CSRF protection
            Expires = DateTimeOffset.UtcNow.AddDays(7), // Cookie lasts 7 days (changed from 24 hours)
            Path = "/",
            IsEssential = true // Mark as essential to avoid deletion
        };

        Response.Cookies.Append("auth_token", token, cookieOptions);
        
        _logger.LogInformation("Auth cookie set successfully with 7-day expiry");
    }
}
