using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Data;
using student_room_finder_api.Models;

namespace student_room_finder_api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class UsersController : ControllerBase
{
    private readonly ApplicationDbContext _context;
    private readonly ILogger<UsersController> _logger;

    public UsersController(ApplicationDbContext context, ILogger<UsersController> logger)
    {
        _context = context;
        _logger = logger;
    }

    /// <summary>
    /// Lấy thông tin công khai của người dùng
    /// </summary>
    [HttpGet("{id}/public-profile")]
    public async Task<ActionResult<object>> GetPublicProfile(Guid id)
    {
        try
        {
            var user = await _context.Users
                .Include(u => u.Profile)
                .FirstOrDefaultAsync(u => u.Id == id);

            if (user == null)
            {
                return NotFound(new { message = "Không tìm thấy người dùng" });
            }

            // Đếm số bài đăng của người dùng
            var totalListings = await _context.Listings
                .Where(l => l.UserId == id && l.Status != "Hidden")
                .CountAsync();

            var result = new
            {
                id = user.Id,
                username = user.Email ?? user.Phone ?? user.FullName,
                fullName = user.FullName,
                phone = user.Phone,
                avatarUrl = user.Profile?.AvatarUrl,
                bio = user.Profile?.Bio,
                createdAt = user.CreatedAt,
                totalListings = totalListings
            };

            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting public profile for user {UserId}", id);
            return StatusCode(500, new { message = "Lỗi hệ thống" });
        }
    }
}
