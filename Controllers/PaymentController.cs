using Microsoft.AspNetCore.Mvc;
using student_room_finder_api.DTOs;
using student_room_finder_api.Services;

namespace student_room_finder_api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class PaymentController : ControllerBase
{
  private readonly IPayOSService _payOSService;
  private readonly ILogger<PaymentController> _logger;

  public PaymentController(IPayOSService payOSService, ILogger<PaymentController> logger)
  {
    _payOSService = payOSService;
    _logger = logger;
  }

  /// <summary>
  /// Webhook callback từ PayOS khi thanh toán hoàn tất
  /// </summary>
  [HttpPost("webhook")]
  public async Task<IActionResult> HandleWebhook([FromBody] PayOSWebhookDto webhook)
  {
    _logger.LogInformation("Received PayOS webhook: Code={Code}, OrderCode={OrderCode}",
      webhook.Code, webhook.Data?.OrderCode);

    try
    {
      var result = await _payOSService.HandleWebhookAsync(webhook);

      if (result)
      {
        return Ok(new { success = true });
      }

      return BadRequest(new { success = false, message = "Failed to process webhook" });
    }
    catch (Exception ex)
    {
      _logger.LogError(ex, "Error processing PayOS webhook");
      return StatusCode(500, new { success = false, message = "Internal server error" });
    }
  }

  /// <summary>
  /// Endpoint để PayOS redirect sau khi thanh toán thành công
  /// (Frontend sẽ gọi API check status để verify)
  /// </summary>
  [HttpGet("success")]
  public IActionResult PaymentSuccess([FromQuery] long orderCode, [FromQuery] string status)
  {
    _logger.LogInformation("Payment success redirect: OrderCode={OrderCode}, Status={Status}", orderCode, status);

    // Redirect về frontend
    var frontendUrl = $"http://localhost:4200/payment/success?orderCode={orderCode}&status={status}";
    return Redirect(frontendUrl);
  }

  /// <summary>
  /// Endpoint để PayOS redirect khi hủy thanh toán
  /// </summary>
  [HttpGet("cancel")]
  public IActionResult PaymentCancel([FromQuery] long orderCode)
  {
    _logger.LogInformation("Payment cancelled: OrderCode={OrderCode}", orderCode);

    // Redirect về frontend
    var frontendUrl = $"http://localhost:4200/payment/cancel?orderCode={orderCode}";
    return Redirect(frontendUrl);
  }

  /// <summary>
  /// Kiểm tra trạng thái thanh toán (public endpoint)
  /// </summary>
  [HttpGet("status/{orderCode}")]
  public async Task<ActionResult<PaymentStatusResponse>> CheckStatus(long orderCode)
  {
    var status = await _payOSService.GetPaymentStatusAsync(orderCode);

    if (status == null)
    {
      return NotFound(new { message = "Không tìm thấy thông tin thanh toán" });
    }

    return Ok(status);
  }
}
