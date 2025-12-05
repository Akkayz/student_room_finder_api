using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Data;
using student_room_finder_api.DTOs;
using student_room_finder_api.Models;

namespace student_room_finder_api.Services;

public class WalletService : IWalletService
{
  private readonly ApplicationDbContext _context;
  private readonly ILogger<WalletService> _logger;

  public WalletService(ApplicationDbContext context, ILogger<WalletService> logger)
  {
    _context = context;
    _logger = logger;
  }

  public async Task<Wallet> GetOrCreateWalletAsync(Guid userId)
  {
    var wallet = await _context.Wallets
      .FirstOrDefaultAsync(w => w.UserId == userId);

    if (wallet == null)
    {
      wallet = new Wallet
      {
        UserId = userId,
        Balance = 0
      };
      _context.Wallets.Add(wallet);
      await _context.SaveChangesAsync();
    }

    return wallet;
  }

  public async Task<WalletDto?> GetWalletAsync(Guid userId)
  {
    var wallet = await GetOrCreateWalletAsync(userId);

    return new WalletDto
    {
      Id = wallet.Id,
      Balance = wallet.Balance,
      CreatedAt = wallet.CreatedAt,
      UpdatedAt = wallet.UpdatedAt
    };
  }

  public async Task<decimal> GetBalanceAsync(Guid userId)
  {
    var wallet = await GetOrCreateWalletAsync(userId);
    return wallet.Balance;
  }

  public async Task<List<TransactionDto>> GetTransactionsAsync(Guid userId, int page = 1, int pageSize = 20)
  {
    var wallet = await _context.Wallets
      .FirstOrDefaultAsync(w => w.UserId == userId);

    if (wallet == null)
    {
      return new List<TransactionDto>();
    }

    var transactions = await _context.Transactions
      .Where(t => t.WalletId == wallet.Id)
      .OrderByDescending(t => t.CreatedAt)
      .Skip((page - 1) * pageSize)
      .Take(pageSize)
      .Select(t => new TransactionDto
      {
        Id = t.Id,
        Type = t.Type,
        Amount = t.Amount,
        Description = t.Description,
        Status = t.Status,
        CreatedAt = t.CreatedAt,
        TransactionCode = t.TransactionCode,
        PaidAt = t.PaidAt,
        BankName = t.BankName,
        AccountNumber = t.AccountNumber,
        PaymentOrderCode = t.PaymentOrderCode
      })
      .ToListAsync();

    return transactions;
  }

  public async Task<bool> DepositAsync(Guid userId, decimal amount, long paymentOrderCode, string? description = null, PaymentDetails? paymentDetails = null)
  {
    using var transaction = await _context.Database.BeginTransactionAsync();

    try
    {
      // Kiểm tra xem giao dịch đã được xử lý chưa (tránh cộng tiền 2 lần)
      var existingTransaction = await _context.Transactions
        .FirstOrDefaultAsync(t => t.PaymentOrderCode == paymentOrderCode);

      if (existingTransaction != null && existingTransaction.Status == "completed")
      {
        _logger.LogInformation("Transaction {OrderCode} already completed, skipping deposit", paymentOrderCode);
        return true; // Đã xử lý rồi, không cần làm gì thêm
      }

      var wallet = await GetOrCreateWalletAsync(userId);

      // Cập nhật số dư
      wallet.Balance += amount;
      wallet.UpdatedAt = DateTime.UtcNow;

      // Cập nhật transaction status
      if (existingTransaction != null)
      {
        existingTransaction.Status = "completed";
        existingTransaction.UpdatedAt = DateTime.UtcNow;
        
        // Cập nhật thông tin chi tiết thanh toán nếu có
        if (paymentDetails != null)
        {
          existingTransaction.TransactionCode = paymentDetails.TransactionCode;
          existingTransaction.PaidAt = paymentDetails.PaidAt ?? DateTime.UtcNow;
          existingTransaction.BankName = paymentDetails.BankName;
          existingTransaction.AccountNumber = paymentDetails.AccountNumber;
        }
        else
        {
          existingTransaction.PaidAt = DateTime.UtcNow;
        }
      }
      else
      {
        // Tạo transaction mới nếu chưa có
        var newTransaction = new Transaction
        {
          WalletId = wallet.Id,
          Type = "deposit",
          Amount = amount,
          Description = description ?? $"Nạp tiền qua PayOS",
          PaymentOrderCode = paymentOrderCode,
          Status = "completed",
          PaidAt = paymentDetails?.PaidAt ?? DateTime.UtcNow,
          TransactionCode = paymentDetails?.TransactionCode,
          BankName = paymentDetails?.BankName,
          AccountNumber = paymentDetails?.AccountNumber
        };
        _context.Transactions.Add(newTransaction);
      }

      await _context.SaveChangesAsync();
      await transaction.CommitAsync();

      _logger.LogInformation("Deposit successful: OrderCode={OrderCode}, Amount={Amount}, UserId={UserId}", 
        paymentOrderCode, amount, userId);

      return true;
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error during deposit: OrderCode={OrderCode}", paymentOrderCode);
      await transaction.RollbackAsync();
      return false;
    }
  }

  public async Task<bool> DeductAsync(Guid userId, decimal amount, string? description = null)
  {
    using var transaction = await _context.Database.BeginTransactionAsync();

    try
    {
      var wallet = await GetOrCreateWalletAsync(userId);

      if (wallet.Balance < amount)
      {
        return false; // Không đủ số dư
      }

      // Trừ số dư
      wallet.Balance -= amount;
      wallet.UpdatedAt = DateTime.UtcNow;

      // Tạo transaction
      var newTransaction = new Transaction
      {
        WalletId = wallet.Id,
        Type = "purchase",
        Amount = -amount, // Số âm cho deduction
        Description = description,
        Status = "completed"
      };
      _context.Transactions.Add(newTransaction);

      await _context.SaveChangesAsync();
      await transaction.CommitAsync();

      return true;
    }
    catch
    {
      await transaction.RollbackAsync();
      return false;
    }
  }

  public async Task<Transaction> CreatePendingDepositAsync(Guid userId, decimal amount, long orderCode)
  {
    var wallet = await GetOrCreateWalletAsync(userId);

    var transaction = new Transaction
    {
      WalletId = wallet.Id,
      Type = "deposit",
      Amount = amount,
      Description = $"Nạp {amount:N0}đ qua PayOS",
      PaymentOrderCode = orderCode,
      Status = "pending"
    };

    _context.Transactions.Add(transaction);
    await _context.SaveChangesAsync();

    return transaction;
  }

  public async Task<bool> UpdateTransactionStatusAsync(long orderCode, string status)
  {
    var transaction = await _context.Transactions
      .FirstOrDefaultAsync(t => t.PaymentOrderCode == orderCode);

    if (transaction == null)
    {
      return false;
    }

    transaction.Status = status;
    transaction.UpdatedAt = DateTime.UtcNow;

    await _context.SaveChangesAsync();
    return true;
  }
}
