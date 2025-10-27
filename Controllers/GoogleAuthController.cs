using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using student_room_finder_api.Services;
using student_room_finder_api.DTOs;

namespace student_room_finder_api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class GoogleAuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly ILogger<GoogleAuthController> _logger;

    public GoogleAuthController(IAuthService authService, ILogger<GoogleAuthController> logger)
    {
        _authService = authService;
        _logger = logger;
    }

    [HttpGet("google-login")]
    public IActionResult GoogleLogin()
    {
        var properties = new AuthenticationProperties
        {
            RedirectUri = Url.Action("GoogleCallback")
        };
        
        return Challenge(properties, GoogleDefaults.AuthenticationScheme);
    }

    [HttpGet("google-callback")]
    public async Task<IActionResult> GoogleCallback()
    {
        try
        {
            var result = await HttpContext.AuthenticateAsync(GoogleDefaults.AuthenticationScheme);
            
            if (!result.Succeeded)
            {
                _logger.LogWarning("Google authentication failed");
                return Redirect($"{Request.Scheme}://{Request.Host}/login?error=google_auth_failed");
            }

            var claims = result.Principal?.Claims.ToList();
            if (claims == null || !claims.Any())
            {
                _logger.LogWarning("No claims received from Google");
                return Redirect($"{Request.Scheme}://{Request.Host}/login?error=no_claims");
            }

            // Extract user information from Google claims
            var email = claims.FirstOrDefault(x => x.Type == ClaimTypes.Email)?.Value;
            var name = claims.FirstOrDefault(x => x.Type == ClaimTypes.Name)?.Value;
            var googleId = claims.FirstOrDefault(x => x.Type == ClaimTypes.NameIdentifier)?.Value;
            var picture = claims.FirstOrDefault(x => x.Type == "picture")?.Value;

            if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(googleId))
            {
                _logger.LogWarning("Missing required Google claims: Email or GoogleId");
                return Redirect($"{Request.Scheme}://{Request.Host}/login?error=missing_claims");
            }

            // Generate username from email (remove @domain.com)
            var username = email.Split('@')[0];
            
            // Handle Google OAuth login/registration
            var response = await _authService.HandleGoogleOAuthAsync(email, name ?? username, googleId, picture);

            if (response.Success)
            {
                // Redirect to frontend with token
                var redirectUrl = $"{Request.Scheme}://{Request.Host}/login?token={response.Token}&success=true";
                return Redirect(redirectUrl);
            }
            else
            {
                _logger.LogWarning("Google OAuth handling failed: {Message}", response.Message);
                return Redirect($"{Request.Scheme}://{Request.Host}/login?error=oauth_failed&message={Uri.EscapeDataString(response.Message)}");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in Google OAuth callback");
            return Redirect($"{Request.Scheme}://{Request.Host}/login?error=server_error");
        }
    }

    [HttpPost("google-login-frontend")]
    public async Task<IActionResult> GoogleLoginFrontend([FromBody] GoogleLoginRequest request)
    {
        try
        {
            if (string.IsNullOrEmpty(request.GoogleId) || string.IsNullOrEmpty(request.Email))
            {
                return BadRequest(new { success = false, message = "Google ID và Email là bắt buộc" });
            }

            var response = await _authService.HandleGoogleOAuthAsync(
                request.Email, 
                request.Name ?? request.Email.Split('@')[0], 
                request.GoogleId, 
                request.Picture
            );

            if (response.Success && !string.IsNullOrEmpty(response.Token))
            {
                // Set HTTP-only cookie with JWT token
                SetAuthCookie(response.Token);
                
                _logger.LogInformation("Google OAuth successful for email: {Email}", request.Email);
                
                // Don't return token in response body
                return Ok(new
                {
                    success = response.Success,
                    message = response.Message,
                    token = (string?)null, // Remove token from response
                    user = response.User
                });
            }

            return Ok(response);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in Google OAuth frontend login");
            return StatusCode(500, new { success = false, message = "Lỗi server khi xử lý Google OAuth" });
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
        
        _logger.LogInformation("Auth cookie set successfully for Google OAuth with 7-day expiry");
    }
}

public class GoogleLoginRequest
{
    public string GoogleId { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? Name { get; set; }
    public string? Picture { get; set; }
}
