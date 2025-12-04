namespace student_room_finder_api.DTOs;

/// <summary>
/// DTO nhận callback từ PayOS (webhook)
/// </summary>
public class PayOSWebhookDto
{
  public string Code { get; set; } = string.Empty;
  public string Desc { get; set; } = string.Empty;
  public bool Success { get; set; }
  public PayOSWebhookData? Data { get; set; }
  public string Signature { get; set; } = string.Empty;
}

public class PayOSWebhookData
{
  public long OrderCode { get; set; }
  public decimal Amount { get; set; }
  public string Description { get; set; } = string.Empty;
  public string AccountNumber { get; set; } = string.Empty;
  public string Reference { get; set; } = string.Empty;
  public string TransactionDateTime { get; set; } = string.Empty;
  public string Currency { get; set; } = string.Empty;
  public string PaymentLinkId { get; set; } = string.Empty;
  public string Code { get; set; } = string.Empty;
  public string Desc { get; set; } = string.Empty;
  public string CounterAccountBankId { get; set; } = string.Empty;
  public string CounterAccountBankName { get; set; } = string.Empty;
  public string CounterAccountName { get; set; } = string.Empty;
  public string CounterAccountNumber { get; set; } = string.Empty;
  public string VirtualAccountName { get; set; } = string.Empty;
  public string VirtualAccountNumber { get; set; } = string.Empty;
}

/// <summary>
/// Request kiểm tra trạng thái thanh toán
/// </summary>
public class CheckPaymentStatusRequest
{
  public long OrderCode { get; set; }
}

/// <summary>
/// Response trạng thái thanh toán
/// </summary>
public class PaymentStatusResponse
{
  public long OrderCode { get; set; }
  public string Status { get; set; } = string.Empty;
  public decimal Amount { get; set; }
  public string? Description { get; set; }
  public DateTime? PaidAt { get; set; }
}
