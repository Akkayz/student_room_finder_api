using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Data;
using student_room_finder_api.DTOs;

namespace student_room_finder_api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class CategoriesController : ControllerBase
{
  private readonly ApplicationDbContext _context;
  private readonly ILogger<CategoriesController> _logger;

  public CategoriesController(ApplicationDbContext context, ILogger<CategoriesController> logger)
  {
    _context = context;
    _logger = logger;
  }

  /// <summary>
  /// Get all categories (Public endpoint)
  /// </summary>
  [HttpGet]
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

  /// <summary>
  /// Get category by ID (Public endpoint)
  /// </summary>
  [HttpGet("{id}")]
  public async Task<ActionResult<CategoryDto>> GetCategory(int id)
  {
    try
    {
      var category = await _context.Categories
        .Where(c => c.Id == id)
        .Select(c => new CategoryDto
        {
          Id = c.Id,
          Name = c.Name,
          Description = c.Description
        })
        .FirstOrDefaultAsync();

      if (category == null)
      {
        return NotFound(new { message = "Không tìm thấy loại tin" });
      }

      return Ok(category);
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting category {Id}", id);
      return StatusCode(500, new { message = "Lỗi khi lấy thông tin loại tin" });
    }
  }
}

