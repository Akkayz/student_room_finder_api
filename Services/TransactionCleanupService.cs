using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Data;
using student_room_finder_api.Models;

namespace student_room_finder_api.Services;

/// <summary>
/// Background service để dọn dẹp các giao dịch pending đã quá hạn
/// </summary>
public class TransactionCleanupService : BackgroundService
{
  private readonly IServiceProvider _serviceProvider;
  private readonly ILogger<TransactionCleanupService> _logger;
  private readonly TimeSpan _checkInterval = TimeSpan.FromMinutes(5); // Kiểm tra mỗi 5 phút
  private readonly TimeSpan _transactionTimeout = TimeSpan.FromMinutes(30); // Hủy sau 30 phút

  public TransactionCleanupService(
    IServiceProvider serviceProvider,
    ILogger<TransactionCleanupService> logger)
  {
    _serviceProvider = serviceProvider;
    _logger = logger;
  }

  protected override async Task ExecuteAsync(CancellationToken stoppingToken)
  {
    _logger.LogInformation("TransactionCleanupService started");

    while (!stoppingToken.IsCancellationRequested)
    {
      try
      {
        await CleanupExpiredTransactionsAsync(stoppingToken);
      }
      catch (Exception ex)
      {
        _logger.LogError(ex, "Error cleaning up expired transactions");
      }

      await Task.Delay(_checkInterval, stoppingToken);
    }
  }

  private async Task CleanupExpiredTransactionsAsync(CancellationToken stoppingToken)
  {
    using var scope = _serviceProvider.CreateScope();
    var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    var payosService = scope.ServiceProvider.GetRequiredService<IPayOSService>();
    var walletService = scope.ServiceProvider.GetRequiredService<IWalletService>();

    var cutoffTime = DateTime.UtcNow - _transactionTimeout;

    // Tìm các giao dịch pending đã quá hạn
    var expiredTransactions = await context.Transactions
      .Include(t => t.Wallet)
      .Where(t => t.Status == "pending"
               && t.Type == "deposit"
               && t.CreatedAt < cutoffTime)
      .ToListAsync(stoppingToken);

    if (expiredTransactions.Count == 0)
    {
      return;
    }

    _logger.LogInformation("Found {Count} expired pending transactions to process", expiredTransactions.Count);

    foreach (var transaction in expiredTransactions)
    {
      try
      {
        // Kiểm tra trạng thái thực tế trên PayOS
        if (transaction.PaymentOrderCode.HasValue)
        {
          var paymentStatus = await payosService.GetPaymentStatusAsync(transaction.PaymentOrderCode.Value);

          if (paymentStatus?.Status == "PAID")
          {
            // Giao dịch đã thanh toán thành công trên PayOS nhưng chưa cập nhật
            _logger.LogWarning("Transaction {TransactionId} was paid but not updated. Completing now.", transaction.Id);

            // Nạp tiền vào ví
            var success = await walletService.DepositAsync(
              transaction.Wallet.UserId,
              transaction.Amount,
              transaction.PaymentOrderCode.Value,
              $"Nạp tiền qua PayOS - Mã GD: {transaction.PaymentOrderCode.Value}",
              null
            );

            if (success)
            {
              _logger.LogInformation("Auto-completed transaction {TransactionId}", transaction.Id);
            }
          }
          else if (paymentStatus?.Status == "CANCELLED" || paymentStatus?.Status == "EXPIRED")
          {
            // Giao dịch đã bị hủy hoặc hết hạn trên PayOS
            _logger.LogInformation("Transaction {TransactionId} was {Status} on PayOS. Marking as expired.",
              transaction.Id, paymentStatus.Status);

            transaction.Status = "expired";
            transaction.UpdatedAt = DateTime.UtcNow;
          }
          else
          {
            // Giao dịch vẫn pending trên PayOS nhưng đã quá thời gian cho phép
            // Hủy trên PayOS
            try
            {
              var cancelled = await payosService.CancelPaymentLinkAsync(transaction.PaymentOrderCode.Value);
              if (cancelled)
              {
                _logger.LogInformation("Cancelled payment {OrderCode} on PayOS", transaction.PaymentOrderCode.Value);
              }
            }
            catch (Exception ex)
            {
              _logger.LogWarning(ex, "Failed to cancel payment {OrderCode} on PayOS", transaction.PaymentOrderCode.Value);
            }

            transaction.Status = "expired";
            transaction.UpdatedAt = DateTime.UtcNow;
          }
        }
        else
        {
          // Không có payment order code, đánh dấu là expired
          transaction.Status = "expired";
          transaction.UpdatedAt = DateTime.UtcNow;
        }
      }
      catch (Exception ex)
      {
        _logger.LogError(ex, "Error processing expired transaction {TransactionId}", transaction.Id);

        // Vẫn đánh dấu là expired để tránh xử lý lại
        transaction.Status = "expired";
        transaction.UpdatedAt = DateTime.UtcNow;
      }
    }

    await context.SaveChangesAsync(stoppingToken);
    _logger.LogInformation("Processed {Count} expired transactions", expiredTransactions.Count);
  }
}
