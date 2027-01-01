using FoodDelivery.Service.Interfaces;
using FoodDelivery.Service.Interfaces.IFinance;
using Microsoft.AspNetCore.Mvc;
using System.Globalization;

namespace FoodDelivery.Controller;

[ApiController]
[Route("api/[controller]")]
public class PaymentController : ControllerBase
{
    private readonly IVnPayService _vnPayService;
    private readonly IOrderService _orderService;
    private readonly IWalletTopUpService? _walletTopUpService;

    public PaymentController(
        IVnPayService vnPayService,
        IOrderService orderService,
        IWalletTopUpService? walletTopUpService = null)
    {
        _vnPayService = vnPayService;
        _orderService = orderService;
        _walletTopUpService = walletTopUpService;
    }

    private static bool TryParseReferenceId(string? rawTxnRef, out Guid referenceId)
    {
        referenceId = Guid.Empty;
        if (string.IsNullOrWhiteSpace(rawTxnRef))
            return false;

        var trimmed = rawTxnRef.Trim();
        var separatorIndex = trimmed.IndexOf('_');
        var idPart = separatorIndex > 0 ? trimmed[..separatorIndex] : trimmed;
        return Guid.TryParse(idPart, out referenceId);
    }

    private static string ResolveVnPayFailureMessage(string responseCode) => responseCode switch
    {
        "24" => "Bạn đã hủy giao dịch thanh toán VNPAY. Đơn hàng vẫn được giữ trong thời hạn thanh toán để bạn thử lại.",
        "11" => "Phiên giao dịch VNPAY đã hết thời gian chờ thanh toán.",
        "51" => "Tài khoản không đủ số dư để thực hiện giao dịch.",
        "65" => "Tài khoản đã vượt quá hạn mức giao dịch trong ngày.",
        _ => "Thanh toán VNPAY thất bại. Bạn có thể thử thanh toán lại trước khi đơn hàng hết hạn."
    };

    /// <summary>
    /// IPN Webhook: VNPay Server gọi ngầm xác nhận giao dịch (hỗ trợ cả Thanh toán đơn hàng &amp; Nạp tiền ví).
    /// </summary>
    [HttpGet("vnpay-ipn")]
    public async Task<IActionResult> VnPayIpn(CancellationToken cancellationToken)
    {
        if (!_vnPayService.ValidateCallback(Request.Query))
            return Ok(new { RspCode = "97", Message = "Invalid Signature" });

        if (!TryParseReferenceId(Request.Query["vnp_TxnRef"], out var referenceId))
            return Ok(new { RspCode = "01", Message = "Order Not Found" });

        if (!long.TryParse(Request.Query["vnp_Amount"], NumberStyles.None, CultureInfo.InvariantCulture, out var paidAmount))
            return Ok(new { RspCode = "04", Message = "Invalid Amount" });

        if (Request.Query["vnp_ResponseCode"] != "00"
            || Request.Query["vnp_TransactionStatus"] != "00")
            return Ok(new { RspCode = "02", Message = "Payment Failed" });

        if (_walletTopUpService is not null && await _walletTopUpService.ExistsAsync(referenceId, cancellationToken))
        {
            var topUpResult = await _walletTopUpService.ProcessVnPayCallbackAsync(
                referenceId,
                paidAmount,
                Request.Query["vnp_TransactionNo"].ToString(),
                cancellationToken);
            if (topUpResult.IsSuccess)
                return Ok(new { RspCode = "00", Message = "Confirm Success" });

            return Ok(new
            {
                RspCode = topUpResult.ErrorCode == "INVALID_PAYMENT_AMOUNT" ? "04" : "99",
                Message = topUpResult.Message ?? "Top-up processing failed"
            });
        }

        var result = await _orderService.ProcessVnPayPaymentAsync(referenceId, paidAmount, cancellationToken);
        if (result.IsSuccess)
            return Ok(new { RspCode = "00", Message = "Confirm Success" });

        var responseCode = result.ErrorCode switch
        {
            "ORDER_NOT_FOUND" => "01",
            "INVALID_PAYMENT_AMOUNT" or "INVALID_PAYMENT_METHOD" => "04",
            _ => "99"
        };
        return Ok(new { RspCode = responseCode, Message = result.Message ?? "Payment processing failed" });
    }

    /// <summary>
    /// Frontend gọi endpoint này để kiểm tra tính hợp lệ khi khách được chuyển hướng về trang web.
    /// </summary>
    [HttpGet("vnpay-verify")]
    public async Task<IActionResult> VerifyPayment(CancellationToken cancellationToken)
    {
        if (!_vnPayService.ValidateCallback(Request.Query))
            return BadRequest(new { success = false, message = "Chữ ký không hợp lệ." });

        var referenceIdStr = Request.Query["vnp_TxnRef"].ToString();
        if (!TryParseReferenceId(referenceIdStr, out var referenceId))
            return BadRequest(new { success = false, message = "Không tìm thấy giao dịch." });

        if (!long.TryParse(Request.Query["vnp_Amount"], NumberStyles.None, CultureInfo.InvariantCulture, out var paidAmount))
            return BadRequest(new { success = false, orderId = referenceId, message = "Số tiền thanh toán không hợp lệ." });

        var isTopUp = _walletTopUpService is not null && await _walletTopUpService.ExistsAsync(referenceId, cancellationToken);
        var responseCode = Request.Query["vnp_ResponseCode"].ToString();
        var transactionStatus = Request.Query["vnp_TransactionStatus"].ToString();
        if (responseCode != "00" || transactionStatus != "00")
        {
            return BadRequest(new
            {
                success = false,
                type = isTopUp ? "topup" : "order",
                orderId = referenceId,
                canRetry = !isTopUp,
                responseCode,
                message = isTopUp
                    ? "Giao dịch nạp tiền VNPAY chưa hoàn tất hoặc đã bị hủy."
                    : ResolveVnPayFailureMessage(responseCode)
            });
        }

        if (isTopUp && _walletTopUpService is not null)
        {
            var topUpResult = await _walletTopUpService.ProcessVnPayCallbackAsync(
                referenceId,
                paidAmount,
                Request.Query["vnp_TransactionNo"].ToString(),
                cancellationToken);
            if (topUpResult.IsSuccess)
                return Ok(new { success = true, type = "topup", topUpId = referenceId, message = "Nạp tiền vào ví thành công!" });

            return BadRequest(new { success = false, type = "topup", topUpId = referenceId, message = topUpResult.Message ?? "Không thể xác nhận nạp ví." });
        }

        var result = await _orderService.ProcessVnPayPaymentAsync(referenceId, paidAmount, cancellationToken);
        if (result.IsSuccess)
            return Ok(new { success = true, type = "order", orderId = referenceId, message = "Thanh toán đã được xác nhận." });

        return BadRequest(new { success = false, type = "order", orderId = referenceId, message = result.Message ?? "Không thể xác nhận thanh toán." });
    }
}
