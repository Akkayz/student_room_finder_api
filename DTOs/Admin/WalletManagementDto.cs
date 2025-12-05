namespace student_room_finder_api.DTOs.Admin;

// ==================== WALLET DTOs ====================

public class WalletListDto
{
  public Guid Id { get; set; }
  public Guid UserId { get; set; }
  public string? UserFullName { get; set; }
  public string? UserEmail { get; set; }
  public string? UserAvatar { get; set; }
  public decimal Balance { get; set; }
  public DateTime CreatedAt { get; set; }
  public DateTime UpdatedAt { get; set; }
  public int TotalTransactions { get; set; }
  public decimal TotalDeposited { get; set; }
  public decimal TotalSpent { get; set; }
  public bool IsVip { get; set; }
  public string? VipBadge { get; set; }
}

public class WalletDetailDto : WalletListDto
{
  public List<TransactionListDto> RecentTransactions { get; set; } = new();
  public List<WalletAuditLogDto> AuditLogs { get; set; } = new();
}

public class TransactionListDto
{
  public Guid Id { get; set; }
  public Guid WalletId { get; set; }
  public Guid UserId { get; set; }
  public string? UserFullName { get; set; }
  public string? UserEmail { get; set; }
  public string Type { get; set; } = string.Empty;
  public decimal Amount { get; set; }
  public string? Description { get; set; }
  public string Status { get; set; } = string.Empty;
  public string? TransactionCode { get; set; }
  public long? PaymentOrderCode { get; set; }
  public string? BankName { get; set; }
  public DateTime CreatedAt { get; set; }
  public DateTime? PaidAt { get; set; }
}

public class WalletAuditLogDto
{
  public Guid Id { get; set; }
  public Guid AdminId { get; set; }
  public string? AdminName { get; set; }
  public string Action { get; set; } = string.Empty;
  public decimal Amount { get; set; }
  public decimal BalanceBefore { get; set; }
  public decimal BalanceAfter { get; set; }
  public string Reason { get; set; } = string.Empty;
  public DateTime CreatedAt { get; set; }
}

public class AdjustBalanceRequest
{
  public decimal Amount { get; set; }
  public string Type { get; set; } = "adjustment"; // deposit, refund, adjustment, penalty
  public string Reason { get; set; } = string.Empty;
}

// ==================== REVENUE STATS DTOs ====================

public class RevenueStatsDto
{
  public decimal TodayRevenue { get; set; }
  public decimal ThisWeekRevenue { get; set; }
  public decimal ThisMonthRevenue { get; set; }
  public decimal TotalRevenue { get; set; }
  public int TodayTransactions { get; set; }
  public int ThisMonthTransactions { get; set; }
  public int TotalTransactions { get; set; }
  public int ActiveVipUsers { get; set; }
  public int TotalVipPurchases { get; set; }
  public decimal AverageOrderValue { get; set; }
  public List<DailyRevenueDto> DailyRevenue { get; set; } = new();
  public List<PackageRevenueDto> PackageRevenue { get; set; } = new();
}

public class DailyRevenueDto
{
  public DateTime Date { get; set; }
  public decimal Revenue { get; set; }
  public int Transactions { get; set; }
  public int VipPurchases { get; set; }
}

public class PackageRevenueDto
{
  public Guid PackageId { get; set; }
  public string PackageName { get; set; } = string.Empty;
  public string Badge { get; set; } = string.Empty;
  public int TotalSales { get; set; }
  public decimal TotalRevenue { get; set; }
  public decimal Percentage { get; set; }
}
