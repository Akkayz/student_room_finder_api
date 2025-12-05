using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Data;
using student_room_finder_api.Models;

namespace student_room_finder_api.Services;

/// <summary>
/// Background service để xử lý tin đăng hết hạn
/// - Chạy mỗi giờ
/// - Gửi thông báo cho tin sắp hết hạn trong 3 ngày
/// - Chuyển status thành 'expired' cho tin đã hết hạn
/// </summary>
public class ListingExpirationService : BackgroundService
{
  private readonly IServiceProvider _serviceProvider;
  private readonly ILogger<ListingExpirationService> _logger;
  private readonly TimeSpan _checkInterval = TimeSpan.FromHours(1);

  public ListingExpirationService(
    IServiceProvider serviceProvider,
    ILogger<ListingExpirationService> logger)
  {
    _serviceProvider = serviceProvider;
    _logger = logger;
  }

  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    _logger.LogInformation("ListingExpirationService started");

    while (!stoppingToken.IsCancellationRequested)
    {
      try
      {
        await ProcessExpiredListingsAsync();
        await SendExpirationWarningsAsync();
      }
      catch (Exception ex)
      {
        _logger.LogError(ex, "Error processing listing expirations");
      }

      await Task.Delay(_checkInterval, stoppingToken);
    }
  }

  /// <summary>
  /// Chuyển các tin đã hết hạn sang status 'expired'
  /// </summary>
  private async Task ProcessExpiredListingsAsync()
  {
    using var scope = _serviceProvider.CreateScope();
    var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

    var now = DateTime.UtcNow;

    // Tìm các tin đã hết hạn nhưng chưa được đánh dấu expired
    var expiredListings = await context.Listings
      .Where(l => l.ExpiresAt != null 
                  && l.ExpiresAt <= now 
                  && l.Status == "published"
                  && l.DeletedAt == null)
      .ToListAsync();

    if (expiredListings.Count == 0) return;

    _logger.LogInformation("Found {Count} expired listings to process", expiredListings.Count);

    foreach (var listing in expiredListings)
    {
      listing.Status = "expired";
      listing.UpdatedAt = now;

      // Tạo notification cho chủ tin
      if (listing.UserId.HasValue)
      {
        var notification = new Notification
        {
          UserId = listing.UserId.Value,
          Title = "Tin đăng đã hết hạn",
          Message = $"Tin đăng \"{listing.Title}\" đã hết hạn. Bạn có thể đăng lại tin này.",
          Type = "listing_expired",
          RelatedType = "listing",
          RelatedId = listing.Id,
          ActionUrl = $"/listings/{listing.Id}",
          IsRead = false,
          CreatedAt = now
        };
        context.Notifications.Add(notification);
      }
    }

    await context.SaveChangesAsync();
    _logger.LogInformation("Processed {Count} expired listings", expiredListings.Count);
  }

  /// <summary>
  /// Gửi thông báo cho tin sắp hết hạn trong 3 ngày
  /// </summary>
  private async Task SendExpirationWarningsAsync()
  {
    using var scope = _serviceProvider.CreateScope();
    var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

    var now = DateTime.UtcNow;
    var warningThreshold = now.AddDays(3);

    // Tìm các tin sắp hết hạn trong 3 ngày
    var expiringListings = await context.Listings
      .Where(l => l.ExpiresAt != null 
                  && l.ExpiresAt > now 
                  && l.ExpiresAt <= warningThreshold
                  && l.Status == "published"
                  && l.DeletedAt == null
                  && l.UserId != null)
      .ToListAsync();

    if (expiringListings.Count == 0) return;

    foreach (var listing in expiringListings)
    {
      // Kiểm tra đã gửi thông báo chưa (trong 24 giờ qua)
      var recentNotification = await context.Notifications
        .AnyAsync(n => n.UserId == listing.UserId!.Value
                      && n.Type == "listing_expiring_soon"
                      && n.RelatedId == listing.Id
                      && n.CreatedAt >= now.AddHours(-24));

      if (recentNotification) continue;

      var daysRemaining = (listing.ExpiresAt!.Value - now).Days;
      
      var notification = new Notification
      {
        UserId = listing.UserId!.Value,
        Title = "Tin đăng sắp hết hạn",
        Message = $"Tin đăng \"{listing.Title}\" sẽ hết hạn trong {daysRemaining} ngày. Hãy gia hạn để tiếp tục hiển thị.",
        Type = "listing_expiring_soon",
        RelatedType = "listing",
        RelatedId = listing.Id,
        ActionUrl = $"/listings/{listing.Id}",
        IsRead = false,
        CreatedAt = now
      };
      context.Notifications.Add(notification);
    }

    await context.SaveChangesAsync();
    _logger.LogInformation("Sent expiration warnings for {Count} listings", expiringListings.Count);
  }
}
