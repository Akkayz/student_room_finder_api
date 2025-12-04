using student_room_finder_api.DTOs;

namespace student_room_finder_api.Services;

public interface IPayOSService
{
  /// <summary>
  /// Tạo link thanh toán PayOS
  /// </summary>
  Task<CreateDepositResponse> CreatePaymentLinkAsync(Guid userId, decimal amount);

  /// <summary>
  /// Kiểm tra trạng thái thanh toán
  /// </summary>
  Task<PaymentStatusResponse?> GetPaymentStatusAsync(long orderCode);

  /// <summary>
  /// Xác thực webhook signature từ PayOS
  /// </summary>
  bool VerifyWebhookSignature(string data, string signature);

  /// <summary>
  /// Xử lý webhook callback từ PayOS
  /// </summary>
  Task<bool> HandleWebhookAsync(PayOSWebhookDto webhook);

  /// <summary>
  /// Hủy link thanh toán
  /// </summary>
  Task<bool> CancelPaymentLinkAsync(long orderCode);
}
