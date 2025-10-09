using Microsoft.AspNetCore.Mvc;
using student_room_finder_api.DTOs;
using student_room_finder_api.Services;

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
                _logger.LogInformation("User registered successfully: {Username}", request.Username);
                return Ok(result);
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
                _logger.LogInformation("User logged in successfully: {Username}", request.Username);
                return Ok(result);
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
}
