using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using student_room_finder_api.DTOs;
using student_room_finder_api.Services;

namespace student_room_finder_api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class WalletController : ControllerBase
{
  private readonly IWalletService _walletService;
  private readonly IPayOSService _payOSService;

  public WalletController(IWalletService walletService, IPayOSService payOSService)
  {
    _walletService = walletService;
    _payOSService = payOSService;
  }

  private Guid GetUserId()
  {
    var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    return Guid.Parse(userIdClaim!);
  }

  /// <summary>
  /// Lấy thông tin ví của user hiện tại
  /// </summary>
  [HttpGet]
  public async Task<ActionResult<WalletDto>> GetWallet()
  {
    var userId = GetUserId();
    var wallet = await _walletService.GetWalletAsync(userId);

    if (wallet == null)
    {
      return NotFound(new { message = "Không tìm thấy ví" });
    }

    return Ok(wallet);
  }

  /// <summary>
  /// Lấy số dư hiện tại
  /// </summary>
  [HttpGet("balance")]
  public async Task<ActionResult<object>> GetBalance()
  {
    var userId = GetUserId();
    var balance = await _walletService.GetBalanceAsync(userId);

    return Ok(new { balance });
  }

  /// <summary>
  /// Lấy lịch sử giao dịch
  /// </summary>
  [HttpGet("transactions")]
  public async Task<ActionResult<List<TransactionDto>>> GetTransactions(
    [FromQuery] int page = 1,
    [FromQuery] int pageSize = 20)
  {
    var userId = GetUserId();
    var transactions = await _walletService.GetTransactionsAsync(userId, page, pageSize);

    return Ok(transactions);
  }

  /// <summary>
  /// Lấy các mức nạp tiền gợi ý
  /// </summary>
  [HttpGet("deposit-options")]
  public ActionResult<DepositOptionsDto> GetDepositOptions()
  {
    return Ok(new DepositOptionsDto());
  }

  /// <summary>
  /// Tạo link thanh toán để nạp tiền
  /// </summary>
  [HttpPost("deposit")]
  public async Task<ActionResult<CreateDepositResponse>> CreateDeposit([FromBody] CreateDepositRequest request)
  {
    if (request.Amount < 10000)
    {
      return BadRequest(new CreateDepositResponse
      {
        Success = false,
        Message = "Số tiền nạp tối thiểu là 10,000đ"
      });
    }

    if (request.Amount > 10000000)
    {
      return BadRequest(new CreateDepositResponse
      {
        Success = false,
        Message = "Số tiền nạp tối đa là 10,000,000đ"
      });
    }

    var userId = GetUserId();
    var result = await _payOSService.CreatePaymentLinkAsync(userId, request.Amount);

    if (!result.Success)
    {
      return BadRequest(result);
    }

    return Ok(result);
  }

  /// <summary>
  /// Kiểm tra trạng thái thanh toán (public để frontend có thể gọi sau redirect)
  /// </summary>
  [AllowAnonymous]
  [HttpGet("payment-status/{orderCode}")]
  public async Task<ActionResult<PaymentStatusResponse>> CheckPaymentStatus(long orderCode)
  {
    var status = await _payOSService.GetPaymentStatusAsync(orderCode);

    if (status == null)
    {
      return NotFound(new { message = "Không tìm thấy thông tin thanh toán" });
    }

    return Ok(status);
  }

  /// <summary>
  /// Hủy link thanh toán
  /// </summary>
  [HttpPost("cancel-payment/{orderCode}")]
  public async Task<ActionResult> CancelPayment(long orderCode)
  {
    var result = await _payOSService.CancelPaymentLinkAsync(orderCode);

    if (!result)
    {
      return BadRequest(new { message = "Không thể hủy thanh toán" });
    }

    return Ok(new { message = "Đã hủy thanh toán" });
  }
}
