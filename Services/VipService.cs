using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Data;
using student_room_finder_api.DTOs;
using student_room_finder_api.Models;

namespace student_room_finder_api.Services;

public class VipService : IVipService
{
  private readonly ApplicationDbContext _context;
  private readonly IWalletService _walletService;
  private const int DEFAULT_MAX_ACTIVE_LISTINGS = 5; // User thường: tối đa 5 bài đang hoạt động

  public VipService(ApplicationDbContext context, IWalletService walletService)
  {
    _context = context;
    _walletService = walletService;
  }

  public async Task<List<VipPackageDto>> GetAllPackagesAsync()
  {
    return await _context.VipPackages
      .Where(p => p.IsActive)
      .OrderBy(p => p.Price)
      .Select(p => new VipPackageDto
      {
        Id = p.Id,
        Name = p.Name,
        Description = p.Description,
        Price = p.Price,
        DurationDays = p.DurationDays,
        MaxListings = p.MaxListings,
        PriorityLevel = p.PriorityLevel,
        SkipReview = p.SkipReview,
        Badge = p.Badge
      })
      .ToListAsync();
  }

  public async Task<VipPackageDto?> GetPackageAsync(Guid packageId)
  {
    var package = await _context.VipPackages
      .Where(p => p.Id == packageId && p.IsActive)
      .FirstOrDefaultAsync();

    if (package == null) return null;

    return new VipPackageDto
    {
      Id = package.Id,
      Name = package.Name,
      Description = package.Description,
      Price = package.Price,
      DurationDays = package.DurationDays,
      MaxListings = package.MaxListings,
      PriorityLevel = package.PriorityLevel,
      SkipReview = package.SkipReview,
      Badge = package.Badge
    };
  }

  public async Task<UserSubscriptionDto?> GetActiveSubscriptionAsync(Guid userId)
  {
    var now = DateTime.UtcNow;

    // Lấy subscription và kiểm tra hết hạn
    var subscription = await _context.UserSubscriptions
      .Include(s => s.Package)
      .Where(s => s.UserId == userId && s.Status == "active")
      .OrderByDescending(s => s.EndDate)
      .FirstOrDefaultAsync();

    if (subscription == null) return null;

    // Kiểm tra hết hạn - cập nhật status nếu cần
    if (subscription.EndDate < now)
    {
      subscription.Status = "expired";
      await _context.SaveChangesAsync();
      return null;
    }

    return new UserSubscriptionDto
    {
      Id = subscription.Id,
      PackageId = subscription.PackageId,
      PackageName = subscription.Package.Name,
      Badge = subscription.Package.Badge,
      StartDate = subscription.StartDate,
      EndDate = subscription.EndDate,
      Status = subscription.Status,
      DaysRemaining = (int)(subscription.EndDate - now).TotalDays,
      MaxListings = subscription.Package.MaxListings,
      PriorityLevel = subscription.Package.PriorityLevel,
      SkipReview = subscription.Package.SkipReview
    };
  }

  public async Task<PurchaseVipResponse> PurchasePackageAsync(Guid userId, Guid packageId)
  {
    var package = await _context.VipPackages
      .FirstOrDefaultAsync(p => p.Id == packageId && p.IsActive);

    if (package == null)
    {
      return new PurchaseVipResponse
      {
        Success = false,
        Message = "Gói VIP không tồn tại hoặc đã ngừng cung cấp"
      };
    }

    var now = DateTime.UtcNow;

    // Lấy tất cả subscription đang active của user
    var existingSubscriptions = await _context.UserSubscriptions
      .Include(s => s.Package)
      .Where(s => s.UserId == userId && s.Status == "active" && s.EndDate > now)
      .ToListAsync();

    // Kiểm tra nếu đang có gói cao hơn và muốn mua gói thấp hơn
    var currentHighestPackage = existingSubscriptions
      .OrderByDescending(s => s.Package.PriorityLevel)
      .FirstOrDefault();

    if (currentHighestPackage != null && package.PriorityLevel < currentHighestPackage.Package.PriorityLevel)
    {
      return new PurchaseVipResponse
      {
        Success = false,
        Message = $"Bạn đang sử dụng gói {currentHighestPackage.Package.Name} (cao hơn gói {package.Name}). Không thể mua gói thấp hơn. Vui lòng chờ gói hiện tại hết hạn hoặc chọn gói cao hơn."
      };
    }

    // Kiểm tra số dư
    var balance = await _walletService.GetBalanceAsync(userId);
    if (balance < package.Price)
    {
      return new PurchaseVipResponse
      {
        Success = false,
        Message = $"Số dư không đủ. Cần {package.Price:N0}đ, hiện có {balance:N0}đ",
        NewBalance = balance
      };
    }

    // Trừ tiền
    var deducted = await _walletService.DeductAsync(userId, package.Price, $"Mua gói VIP {package.Name}");
    if (!deducted)
    {
      return new PurchaseVipResponse
      {
        Success = false,
        Message = "Không thể trừ tiền từ ví. Vui lòng thử lại"
      };
    }

    // Tính tổng số ngày còn lại từ tất cả các subscription đang active
    int totalRemainingDays = 0;
    string upgradeMessage = "";
    bool isUpgrade = existingSubscriptions.Any();

    if (isUpgrade)
    {
      foreach (var sub in existingSubscriptions)
      {
        var subEndDate = DateTime.SpecifyKind(sub.EndDate, DateTimeKind.Utc);
        var subStartDate = DateTime.SpecifyKind(sub.StartDate, DateTimeKind.Utc);
        
        // Tính số ngày còn lại của subscription này
        var effectiveStart = subStartDate > now ? subStartDate : now;
        var remainingDays = (int)Math.Ceiling((subEndDate - effectiveStart).TotalDays);
        
        if (remainingDays > 0)
        {
          totalRemainingDays += remainingDays;
        }

        // Đánh dấu subscription cũ là đã được nâng cấp/gia hạn
        sub.Status = "upgraded";
      }

      if (totalRemainingDays > 0)
      {
        upgradeMessage = $" (đã cộng thêm {totalRemainingDays} ngày từ gói cũ)";
      }
    }

    // Tạo subscription mới với thời gian = gói mới + thời gian còn lại từ gói cũ
    var newSubscription = new UserSubscription
    {
      UserId = userId,
      PackageId = packageId,
      StartDate = now,
      EndDate = now.AddDays(package.DurationDays + totalRemainingDays),
      Status = "active",
      CreatedAt = now
    };

    _context.UserSubscriptions.Add(newSubscription);
    await _context.SaveChangesAsync();

    var newBalance = await _walletService.GetBalanceAsync(userId);
    var totalDays = package.DurationDays + totalRemainingDays;

    return new PurchaseVipResponse
    {
      Success = true,
      Message = isUpgrade
        ? $"Nâng cấp lên gói VIP {package.Name} thành công! Thời hạn: {totalDays} ngày{upgradeMessage}"
        : $"Đăng ký gói VIP {package.Name} thành công! Thời hạn: {package.DurationDays} ngày",
      Subscription = new UserSubscriptionDto
      {
        Id = newSubscription.Id,
        PackageId = package.Id,
        PackageName = package.Name,
        Badge = package.Badge,
        StartDate = newSubscription.StartDate,
        EndDate = newSubscription.EndDate,
        Status = newSubscription.Status,
        DaysRemaining = totalDays,
        MaxListings = package.MaxListings,
        PriorityLevel = package.PriorityLevel,
        SkipReview = package.SkipReview
      },
      NewBalance = newBalance
    };
  }

  public async Task<bool> IsVipUserAsync(Guid userId)
  {
    var subscription = await GetActiveSubscriptionAsync(userId);
    return subscription != null;
  }

  public async Task<int?> GetMaxListingsPerMonthAsync(Guid userId)
  {
    var subscription = await GetActiveSubscriptionAsync(userId);

    if (subscription == null)
    {
      return DEFAULT_MAX_ACTIVE_LISTINGS; // User thường: tối đa 5 bài đang hoạt động
    }

    return subscription.MaxListings; // null = unlimited
  }

  public async Task<bool> ShouldAutoApproveAsync(Guid userId)
  {
    var subscription = await GetActiveSubscriptionAsync(userId);
    return subscription?.SkipReview ?? false;
  }

  public async Task<int> GetPriorityLevelAsync(Guid userId)
  {
    var subscription = await GetActiveSubscriptionAsync(userId);
    return subscription?.PriorityLevel ?? 0;
  }

  /// <summary>
  /// Đếm số bài đăng đang hoạt động (chưa bị xóa) của user
  /// </summary>
  public async Task<int> CountActiveListingsAsync(Guid userId)
  {
    return await _context.Listings
      .CountAsync(l => l.UserId == userId && l.DeletedAt == null);
  }

  /// <summary>
  /// Đếm số bài đăng trong tháng hiện tại (cho VIP packages có giới hạn theo tháng)
  /// </summary>
  public async Task<int> CountListingsThisMonthAsync(Guid userId)
  {
    var now = DateTime.UtcNow;
    var startOfMonth = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

    return await _context.Listings
      .CountAsync(l => l.UserId == userId 
        && l.CreatedAt >= startOfMonth 
        && l.DeletedAt == null);
  }

  public async Task<(bool CanPost, string? Reason)> CanCreateListingAsync(Guid userId)
  {
    var subscription = await GetActiveSubscriptionAsync(userId);
    
    if (subscription == null)
    {
      // User thường: giới hạn tổng số bài đang hoạt động
      var activeCount = await CountActiveListingsAsync(userId);
      
      if (activeCount >= DEFAULT_MAX_ACTIVE_LISTINGS)
      {
        return (false, $"Bạn đã đạt giới hạn {DEFAULT_MAX_ACTIVE_LISTINGS} bài đăng. Xóa bớt bài cũ hoặc nâng cấp VIP để đăng thêm!");
      }
      
      return (true, null);
    }
    
    // VIP user
    var maxListings = subscription.MaxListings;
    
    if (maxListings == null)
    {
      // Unlimited
      return (true, null);
    }

    // VIP có giới hạn theo tháng
    var monthlyCount = await CountListingsThisMonthAsync(userId);
    
    if (monthlyCount >= maxListings)
    {
      return (false, $"Bạn đã đạt giới hạn {maxListings} bài đăng/tháng của gói {subscription.PackageName}. Nâng cấp gói cao hơn để đăng thêm!");
    }

    return (true, null);
  }
}
