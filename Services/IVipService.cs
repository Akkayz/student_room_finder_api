using student_room_finder_api.DTOs;
using student_room_finder_api.Models;

namespace student_room_finder_api.Services;

public interface IVipService
{
  /// <summary>
  /// Lấy danh sách tất cả gói VIP đang active
  /// </summary>
  Task<List<VipPackageDto>> GetAllPackagesAsync();

  /// <summary>
  /// Lấy thông tin chi tiết gói VIP
  /// </summary>
  Task<VipPackageDto?> GetPackageAsync(Guid packageId);

  /// <summary>
  /// Lấy subscription hiện tại của user (kiểm tra hết hạn mỗi request)
  /// </summary>
  Task<UserSubscriptionDto?> GetActiveSubscriptionAsync(Guid userId);

  /// <summary>
  /// Mua gói VIP (trừ tiền từ ví, tạo/gia hạn subscription)
  /// </summary>
  Task<PurchaseVipResponse> PurchasePackageAsync(Guid userId, Guid packageId);

  /// <summary>
  /// Kiểm tra user có phải VIP không
  /// </summary>
  Task<bool> IsVipUserAsync(Guid userId);

  /// <summary>
  /// Lấy số bài đăng tối đa trong tháng của user
  /// </summary>
  Task<int?> GetMaxListingsPerMonthAsync(Guid userId);

  /// <summary>
  /// Kiểm tra bài đăng có được auto-approve không
  /// </summary>
  Task<bool> ShouldAutoApproveAsync(Guid userId);

  /// <summary>
  /// Lấy priority level để sắp xếp listings
  /// </summary>
  Task<int> GetPriorityLevelAsync(Guid userId);

  /// <summary>
  /// Đếm số bài đăng đang hoạt động (chưa bị xóa)
  /// </summary>
  Task<int> CountActiveListingsAsync(Guid userId);

  /// <summary>
  /// Đếm số bài đăng trong tháng hiện tại
  /// </summary>
  Task<int> CountListingsThisMonthAsync(Guid userId);

  /// <summary>
  /// Kiểm tra user có thể đăng bài mới không
  /// </summary>
  Task<(bool CanPost, string? Reason)> CanCreateListingAsync(Guid userId);
}
