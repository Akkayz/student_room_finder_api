using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using student_room_finder_api.Data;
using student_room_finder_api.DTOs;

namespace student_room_finder_api.Services;

public class PayOSService : IPayOSService
{
  private readonly IConfiguration _configuration;
  private readonly ApplicationDbContext _context;
  private readonly IWalletService _walletService;
  private readonly HttpClient _httpClient;
  private readonly ILogger<PayOSService> _logger;

  private const string PAYOS_API_URL = "https://api-merchant.payos.vn";

  public PayOSService(
    IConfiguration configuration,
    ApplicationDbContext context,
    IWalletService walletService,
    HttpClient httpClient,
    ILogger<PayOSService> logger)
  {
    _configuration = configuration;
    _context = context;
    _walletService = walletService;
    _httpClient = httpClient;
    _logger = logger;
  }

  private string ClientId => _configuration["PayOS:ClientId"] ?? "";
  private string ApiKey => _configuration["PayOS:ApiKey"] ?? "";
  private string ChecksumKey => _configuration["PayOS:ChecksumKey"] ?? "";
  private string ReturnUrl => _configuration["PayOS:ReturnUrl"] ?? "http://localhost:4200/payment/success";
  private string CancelUrl => _configuration["PayOS:CancelUrl"] ?? "http://localhost:4200/payment/cancel";

  public async Task<CreateDepositResponse> CreatePaymentLinkAsync(Guid userId, decimal amount)
  {
    try
    {
      // Validate amount
      if (amount < 10000)
      {
        return new CreateDepositResponse
        {
          Success = false,
          Message = "Số tiền nạp tối thiểu là 10,000đ"
        };
      }

      if (amount > 10000000)
      {
        return new CreateDepositResponse
        {
          Success = false,
          Message = "Số tiền nạp tối đa là 10,000,000đ"
        };
      }

      // Tạo order code unique (timestamp + random)
      var orderCode = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + new Random().Next(1000, 9999);

      // Tạo pending transaction
      await _walletService.CreatePendingDepositAsync(userId, amount, orderCode);

      // Tạo signature
      var dataToSign = $"amount={(int)amount}&cancelUrl={CancelUrl}&description=Nap tien vi&orderCode={orderCode}&returnUrl={ReturnUrl}";
      var signature = CreateSignature(dataToSign);

      // Gọi API PayOS
      var requestBody = new
      {
        orderCode = orderCode,
        amount = (int)amount,
        description = "Nap tien vi",
        cancelUrl = CancelUrl,
        returnUrl = ReturnUrl,
        signature = signature
      };

      var request = new HttpRequestMessage(HttpMethod.Post, $"{PAYOS_API_URL}/v2/payment-requests");
      request.Headers.Add("x-client-id", ClientId);
      request.Headers.Add("x-api-key", ApiKey);
      request.Content = new StringContent(JsonSerializer.Serialize(requestBody), Encoding.UTF8, "application/json");

      var response = await _httpClient.SendAsync(request);
      var responseContent = await response.Content.ReadAsStringAsync();

      if (!response.IsSuccessStatusCode)
      {
        _logger.LogError("PayOS API error: {StatusCode} - {Response}", response.StatusCode, responseContent);
        return new CreateDepositResponse
        {
          Success = false,
          Message = "Không thể tạo link thanh toán. Vui lòng thử lại sau"
        };
      }

      var payosResponse = JsonSerializer.Deserialize<PayOSCreatePaymentResponse>(responseContent, new JsonSerializerOptions
      {
        PropertyNameCaseInsensitive = true
      });

      if (payosResponse?.Code != "00")
      {
        _logger.LogError("PayOS create payment failed: {Code} - {Desc}", payosResponse?.Code, payosResponse?.Desc);
        return new CreateDepositResponse
        {
          Success = false,
          Message = payosResponse?.Desc ?? "Không thể tạo link thanh toán"
        };
      }

      return new CreateDepositResponse
      {
        Success = true,
        Message = "Tạo link thanh toán thành công",
        PaymentUrl = payosResponse?.Data?.CheckoutUrl,
        OrderCode = orderCode
      };
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error creating payment link for user {UserId}", userId);
      return new CreateDepositResponse
      {
        Success = false,
        Message = "Có lỗi xảy ra khi tạo link thanh toán"
      };
    }
  }

  public async Task<PaymentStatusResponse?> GetPaymentStatusAsync(long orderCode)
  {
    try
    {
      _logger.LogInformation("Checking payment status for orderCode: {OrderCode}", orderCode);
      
      var request = new HttpRequestMessage(HttpMethod.Get, $"{PAYOS_API_URL}/v2/payment-requests/{orderCode}");
      request.Headers.Add("x-client-id", ClientId);
      request.Headers.Add("x-api-key", ApiKey);

      var response = await _httpClient.SendAsync(request);
      var responseContent = await response.Content.ReadAsStringAsync();
      
      _logger.LogInformation("PayOS API response: StatusCode={StatusCode}, Body={Body}", 
        response.StatusCode, responseContent);

      if (!response.IsSuccessStatusCode)
      {
        _logger.LogError("PayOS get status error: {StatusCode}", response.StatusCode);
        return null;
      }

      var payosResponse = JsonSerializer.Deserialize<PayOSGetPaymentResponse>(responseContent, new JsonSerializerOptions
      {
        PropertyNameCaseInsensitive = true
      });

      if (payosResponse?.Data == null) 
      {
        _logger.LogWarning("PayOS response data is null");
        return null;
      }

      var status = payosResponse.Data.Status ?? "unknown";
      _logger.LogInformation("PayOS status: {Status}, Amount: {Amount}", status, payosResponse.Data.Amount);

      // Nếu PayOS báo PAID và transaction chưa hoàn thành -> tự động xác nhận
      if (status.Equals("PAID", StringComparison.OrdinalIgnoreCase))
      {
        _logger.LogInformation("Status is PAID, calling ConfirmPaymentIfPendingAsync");
        await ConfirmPaymentIfPendingAsync(orderCode, payosResponse.Data.Amount);
      }
      else if (status.Equals("CANCELLED", StringComparison.OrdinalIgnoreCase))
      {
        await CancelPaymentIfPendingAsync(orderCode);
      }

      return new PaymentStatusResponse
      {
        OrderCode = orderCode,
        Status = status,
        Amount = payosResponse.Data.Amount,
        Description = payosResponse.Data.Description
      };
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error getting payment status for order {OrderCode}", orderCode);
      return null;
    }
  }

  /// <summary>
  /// Xác nhận thanh toán nếu transaction đang pending
  /// </summary>
  private async Task ConfirmPaymentIfPendingAsync(long orderCode, decimal amount)
  {
    _logger.LogInformation("ConfirmPaymentIfPendingAsync called: orderCode={OrderCode}, amount={Amount}", orderCode, amount);
    
    var transaction = await _context.Transactions
      .Include(t => t.Wallet)
      .FirstOrDefaultAsync(t => t.PaymentOrderCode == orderCode);

    if (transaction == null)
    {
      _logger.LogWarning("Transaction not found for orderCode: {OrderCode}", orderCode);
      return;
    }
    
    _logger.LogInformation("Found transaction: Id={Id}, Status={Status}", transaction.Id, transaction.Status);

    if (transaction.Status != "pending")
    {
      _logger.LogInformation("Transaction already processed, status: {Status}", transaction.Status);
      return;
    }

    _logger.LogInformation("Auto-confirming payment for order {OrderCode}, UserId={UserId}", 
      orderCode, transaction.Wallet.UserId);

    // Nạp tiền vào ví (không có payment details khi auto-confirm từ status check)
    var success = await _walletService.DepositAsync(
      transaction.Wallet.UserId,
      amount,
      orderCode,
      $"Nạp tiền qua PayOS - Mã GD: {orderCode}",
      null // PaymentDetails không có khi check status
    );
    
    _logger.LogInformation("DepositAsync result: {Success}", success);
  }

  /// <summary>
  /// Hủy giao dịch nếu đang pending
  /// </summary>
  private async Task CancelPaymentIfPendingAsync(long orderCode)
  {
    var transaction = await _context.Transactions
      .FirstOrDefaultAsync(t => t.PaymentOrderCode == orderCode && t.Status == "pending");

    if (transaction != null)
    {
      transaction.Status = "cancelled";
      transaction.UpdatedAt = DateTime.UtcNow;
      await _context.SaveChangesAsync();
      _logger.LogInformation("Payment cancelled for order {OrderCode}", orderCode);
    }
  }

  public bool VerifyWebhookSignature(string data, string signature)
  {
    var computedSignature = CreateSignature(data);
    return computedSignature.Equals(signature, StringComparison.OrdinalIgnoreCase);
  }

  public async Task<bool> HandleWebhookAsync(PayOSWebhookDto webhook)
  {
    try
    {
      if (webhook.Data == null)
      {
        _logger.LogWarning("Webhook data is null");
        return false;
      }

      var orderCode = webhook.Data.OrderCode;

      // Tìm transaction
      var transaction = await _context.Transactions
        .Include(t => t.Wallet)
        .FirstOrDefaultAsync(t => t.PaymentOrderCode == orderCode);

      if (transaction == null)
      {
        _logger.LogWarning("Transaction not found for order {OrderCode}", orderCode);
        return false;
      }

      if (transaction.Status == "completed")
      {
        _logger.LogInformation("Transaction {OrderCode} already completed", orderCode);
        return true;
      }

      // Xử lý theo status
      if (webhook.Success && webhook.Data.Code == "00")
      {
        // Parse transaction datetime
        DateTime? paidAt = null;
        if (!string.IsNullOrEmpty(webhook.Data.TransactionDateTime))
        {
          if (DateTime.TryParse(webhook.Data.TransactionDateTime, out var parsedDate))
          {
            paidAt = parsedDate;
          }
        }

        // Tạo payment details từ webhook data
        var paymentDetails = new PaymentDetails
        {
          TransactionCode = webhook.Data.Reference,
          PaidAt = paidAt ?? DateTime.UtcNow,
          BankName = webhook.Data.CounterAccountBankName,
          AccountNumber = webhook.Data.CounterAccountNumber
        };

        // Thanh toán thành công - nạp tiền vào ví
        var success = await _walletService.DepositAsync(
          transaction.Wallet.UserId,
          webhook.Data.Amount,
          orderCode,
          $"Nạp tiền qua PayOS - Mã GD: {orderCode}",
          paymentDetails
        );

        if (success)
        {
          _logger.LogInformation("Successfully deposited {Amount} for order {OrderCode}", webhook.Data.Amount, orderCode);
          return true;
        }
      }
      else
      {
        // Thanh toán thất bại
        await _walletService.UpdateTransactionStatusAsync(orderCode, "failed");
        _logger.LogWarning("Payment failed for order {OrderCode}: {Desc}", orderCode, webhook.Data.Desc);
      }

      return false;
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error handling webhook");
      return false;
    }
  }

  public async Task<bool> CancelPaymentLinkAsync(long orderCode)
  {
    try
    {
      var request = new HttpRequestMessage(HttpMethod.Post, $"{PAYOS_API_URL}/v2/payment-requests/{orderCode}/cancel");
      request.Headers.Add("x-client-id", ClientId);
      request.Headers.Add("x-api-key", ApiKey);

      var response = await _httpClient.SendAsync(request);

      if (response.IsSuccessStatusCode)
      {
        await _walletService.UpdateTransactionStatusAsync(orderCode, "cancelled");
        return true;
      }

      return false;
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error cancelling payment {OrderCode}", orderCode);
      return false;
    }
  }

  private string CreateSignature(string data)
  {
    using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(ChecksumKey));
    var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
    return BitConverter.ToString(hash).Replace("-", "").ToLower();
  }
}

// Internal DTOs for PayOS API responses
internal class PayOSCreatePaymentResponse
{
  public string Code { get; set; } = string.Empty;
  public string Desc { get; set; } = string.Empty;
  public PayOSCreatePaymentData? Data { get; set; }
}

internal class PayOSCreatePaymentData
{
  public string CheckoutUrl { get; set; } = string.Empty;
  public string QrCode { get; set; } = string.Empty;
}

internal class PayOSGetPaymentResponse
{
  public string Code { get; set; } = string.Empty;
  public string Desc { get; set; } = string.Empty;
  public PayOSGetPaymentData? Data { get; set; }
}

internal class PayOSGetPaymentData
{
  public long OrderCode { get; set; }
  public decimal Amount { get; set; }
  public string? Status { get; set; }
  public string? Description { get; set; }
}
