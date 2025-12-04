using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using student_room_finder_api.DTOs;
using student_room_finder_api.Services;

namespace student_room_finder_api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class VipController : ControllerBase
{
  private readonly IVipService _vipService;

  public VipController(IVipService vipService)
  {
    _vipService = vipService;
  }

  private Guid? GetUserId()
  {
    var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    return userIdClaim != null ? Guid.Parse(userIdClaim) : null;
  }

  /// <summary>
  /// Lấy danh sách tất cả gói VIP
  /// </summary>
  [HttpGet("packages")]
  public async Task<ActionResult<List<VipPackageDto>>> GetPackages()
  {
    var packages = await _vipService.GetAllPackagesAsync();
    return Ok(packages);
  }

  /// <summary>
  /// Lấy thông tin chi tiết một gói VIP
  /// </summary>
  [HttpGet("packages/{id}")]
  public async Task<ActionResult<VipPackageDto>> GetPackage(Guid id)
  {
    var package = await _vipService.GetPackageAsync(id);

    if (package == null)
    {
      return NotFound(new { message = "Không tìm thấy gói VIP" });
    }

    return Ok(package);
  }

  /// <summary>
  /// Lấy subscription hiện tại của user
  /// </summary>
  [Authorize]
  [HttpGet("my-subscription")]
  public async Task<ActionResult<UserSubscriptionDto>> GetMySubscription()
  {
    var userId = GetUserId();
    if (userId == null) return Unauthorized();

    var subscription = await _vipService.GetActiveSubscriptionAsync(userId.Value);

    if (subscription == null)
    {
      return Ok(new { isVip = false, message = "Bạn chưa đăng ký gói VIP nào" });
    }

    return Ok(new { isVip = true, subscription });
  }

  /// <summary>
  /// Mua gói VIP
  /// </summary>
  [Authorize]
  [HttpPost("purchase")]
  public async Task<ActionResult<PurchaseVipResponse>> PurchasePackage([FromBody] PurchaseVipRequest request)
  {
    var userId = GetUserId();
    if (userId == null) return Unauthorized();

    var result = await _vipService.PurchasePackageAsync(userId.Value, request.PackageId);

    if (!result.Success)
    {
      return BadRequest(result);
    }

    return Ok(result);
  }

  /// <summary>
  /// Kiểm tra trạng thái VIP của user
  /// </summary>
  [Authorize]
  [HttpGet("status")]
  public async Task<ActionResult> GetVipStatus()
  {
    var userId = GetUserId();
    if (userId == null) return Unauthorized();

    var isVip = await _vipService.IsVipUserAsync(userId.Value);
    var subscription = await _vipService.GetActiveSubscriptionAsync(userId.Value);
    var maxListings = await _vipService.GetMaxListingsPerMonthAsync(userId.Value);
    var currentListings = await _vipService.CountListingsThisMonthAsync(userId.Value);

    return Ok(new
    {
      isVip,
      subscription,
      maxListingsPerMonth = maxListings,
      currentListingsThisMonth = currentListings,
      remainingListings = maxListings == null ? null : maxListings - currentListings
    });
  }

  /// <summary>
  /// Kiểm tra user có thể đăng bài mới không
  /// </summary>
  [Authorize]
  [HttpGet("can-create-listing")]
  public async Task<ActionResult> CanCreateListing()
  {
    var userId = GetUserId();
    if (userId == null) return Unauthorized();

    var (canPost, reason) = await _vipService.CanCreateListingAsync(userId.Value);

    return Ok(new
    {
      canPost,
      reason
    });
  }
}
