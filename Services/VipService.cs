using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Data;
using student_room_finder_api.DTOs;
using student_room_finder_api.Models;

namespace student_room_finder_api.Services;

public class VipService : IVipService
{
  private readonly ApplicationDbContext _context;
  private readonly IWalletService _walletService;
  private const int DEFAULT_MAX_LISTINGS_PER_MONTH = 5; // User thường: 5 bài/tháng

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

    var now = DateTime.UtcNow;

    // Kiểm tra subscription hiện tại để gia hạn (cộng dồn thời gian)
    var existingSubscription = await _context.UserSubscriptions
      .Where(s => s.UserId == userId && s.Status == "active" && s.EndDate > now)
      .OrderByDescending(s => s.EndDate)
      .FirstOrDefaultAsync();

    UserSubscription newSubscription;

    if (existingSubscription != null)
    {
      // Gia hạn: cộng dồn thời gian từ EndDate hiện tại
      newSubscription = new UserSubscription
      {
        UserId = userId,
        PackageId = packageId,
        StartDate = existingSubscription.EndDate,
        EndDate = existingSubscription.EndDate.AddDays(package.DurationDays),
        Status = "active"
      };

      // Cập nhật subscription cũ nếu mua gói khác
      if (existingSubscription.PackageId != packageId)
      {
        // Vẫn giữ subscription cũ chạy đến hết, subscription mới sẽ chạy tiếp
      }
    }
    else
    {
      // Mua mới
      newSubscription = new UserSubscription
      {
        UserId = userId,
        PackageId = packageId,
        StartDate = now,
        EndDate = now.AddDays(package.DurationDays),
        Status = "active"
      };
    }

    _context.UserSubscriptions.Add(newSubscription);
    await _context.SaveChangesAsync();

    var newBalance = await _walletService.GetBalanceAsync(userId);

    return new PurchaseVipResponse
    {
      Success = true,
      Message = existingSubscription != null
        ? $"Gia hạn gói VIP {package.Name} thành công! Thời hạn mới đến {newSubscription.EndDate:dd/MM/yyyy}"
        : $"Đăng ký gói VIP {package.Name} thành công!",
      Subscription = new UserSubscriptionDto
      {
        Id = newSubscription.Id,
        PackageId = package.Id,
        PackageName = package.Name,
        Badge = package.Badge,
        StartDate = newSubscription.StartDate,
        EndDate = newSubscription.EndDate,
        Status = newSubscription.Status,
        DaysRemaining = (int)(newSubscription.EndDate - now).TotalDays,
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
      return DEFAULT_MAX_LISTINGS_PER_MONTH; // User thường: 5 bài/tháng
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

  public async Task<int> CountListingsThisMonthAsync(Guid userId)
  {
    var now = DateTime.UtcNow;
    var startOfMonth = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

    return await _context.Listings
      .CountAsync(l => l.UserId == userId && l.CreatedAt >= startOfMonth);
  }

  public async Task<(bool CanPost, string? Reason)> CanCreateListingAsync(Guid userId)
  {
    var maxListings = await GetMaxListingsPerMonthAsync(userId);
    var currentCount = await CountListingsThisMonthAsync(userId);

    if (maxListings == null)
    {
      // Unlimited
      return (true, null);
    }

    if (currentCount >= maxListings)
    {
      var subscription = await GetActiveSubscriptionAsync(userId);
      if (subscription == null)
      {
        return (false, $"Bạn đã đạt giới hạn {maxListings} bài đăng/tháng. Nâng cấp VIP để đăng thêm!");
      }
      else
      {
        return (false, $"Bạn đã đạt giới hạn {maxListings} bài đăng/tháng của gói {subscription.PackageName}. Nâng cấp gói cao hơn để đăng thêm!");
      }
    }

    return (true, null);
  }
}
