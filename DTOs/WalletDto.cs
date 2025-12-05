namespace student_room_finder_api.DTOs;

/// <summary>
/// DTO hiển thị thông tin ví
/// </summary>
public class WalletDto
{
  public Guid Id { get; set; }
  public decimal Balance { get; set; }
  public DateTime CreatedAt { get; set; }
  public DateTime UpdatedAt { get; set; }
}

/// <summary>
/// DTO hiển thị lịch sử giao dịch
/// </summary>
public class TransactionDto
{
  public Guid Id { get; set; }
  public string Type { get; set; } = string.Empty;
  public decimal Amount { get; set; }
  public string? Description { get; set; }
  public string Status { get; set; } = string.Empty;
  public DateTime CreatedAt { get; set; }
  
  // Chi tiết thanh toán từ PayOS
  public string? TransactionCode { get; set; }
  public DateTime? PaidAt { get; set; }
  public string? BankName { get; set; }
  public string? AccountNumber { get; set; }
  public long? PaymentOrderCode { get; set; }
}

/// <summary>
/// Request tạo link thanh toán nạp tiền
/// </summary>
public class CreateDepositRequest
{
  public decimal Amount { get; set; }
}

/// <summary>
/// Response chứa link thanh toán
/// </summary>
public class CreateDepositResponse
{
  public bool Success { get; set; }
  public string Message { get; set; } = string.Empty;
  public string? PaymentUrl { get; set; }
  public long? OrderCode { get; set; }
}

/// <summary>
/// Các mức nạp tiền gợi ý
/// </summary>
public class DepositOptionsDto
{
  public List<decimal> PresetAmounts { get; set; } = new() { 50000, 100000, 200000, 500000 };
  public decimal MinimumAmount { get; set; } = 10000;
  public decimal MaximumAmount { get; set; } = 10000000;
}
