using student_room_finder_api.DTOs;
using student_room_finder_api.Models;

namespace student_room_finder_api.Services;

/// <summary>
/// Thông tin chi tiết thanh toán từ PayOS
/// </summary>
public class PaymentDetails
{
  public string? TransactionCode { get; set; }
  public DateTime? PaidAt { get; set; }
  public string? BankName { get; set; }
  public string? AccountNumber { get; set; }
}

public interface IWalletService
{
  /// <summary>
  /// Lấy hoặc tạo ví cho user (lazy creation)
  /// </summary>
  Task<Wallet> GetOrCreateWalletAsync(Guid userId);

  /// <summary>
  /// Lấy thông tin ví của user
  /// </summary>
  Task<WalletDto?> GetWalletAsync(Guid userId);

  /// <summary>
  /// Lấy số dư hiện tại
  /// </summary>
  Task<decimal> GetBalanceAsync(Guid userId);

  /// <summary>
  /// Lấy lịch sử giao dịch
  /// </summary>
  Task<List<TransactionDto>> GetTransactionsAsync(Guid userId, int page = 1, int pageSize = 20);

  /// <summary>
  /// Nạp tiền vào ví (sau khi thanh toán thành công)
  /// </summary>
  Task<bool> DepositAsync(Guid userId, decimal amount, long paymentOrderCode, string? description = null, PaymentDetails? paymentDetails = null);

  /// <summary>
  /// Trừ tiền từ ví (mua gói VIP)
  /// </summary>
  Task<bool> DeductAsync(Guid userId, decimal amount, string? description = null);

  /// <summary>
  /// Tạo transaction pending cho việc nạp tiền
  /// </summary>
  Task<Transaction> CreatePendingDepositAsync(Guid userId, decimal amount, long orderCode);

  /// <summary>
  /// Cập nhật trạng thái transaction
  /// </summary>
  Task<bool> UpdateTransactionStatusAsync(long orderCode, string status);
}
