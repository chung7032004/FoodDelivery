using FoodDelivery.Common;
using FoodDelivery.Entities;
using FoodDelivery.Service.Interfaces;
using FoodDelivery.Service.Interfaces.IPayment;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Service.Implements.Payment;

public sealed class WalletPaymentGateway : IPaymentGateway
{
    private readonly IWalletService _walletService;

    public WalletPaymentGateway(IWalletService walletService)
    {
        _walletService = walletService;
    }

    public PaymentMethod Method => PaymentMethod.Wallet;
    public bool RequiresTransaction => true;

    public async Task<Result<PaymentExecutionResult>> ExecuteAsync(
        Order order,
        HttpContext? httpContext,
        CancellationToken ct = default)
    {
        if (order.TotalAmount > 0m)
        {
            try
            {
                await _walletService.DebitAsync(
                    order.CustomerId,
                    order.TotalAmount,
                    WalletTransactionType.OrderPayment,
                    order.Id,
                    $"Thanh toán đơn hàng {order.OrderCode} bằng ví nội bộ.",
                    ct);
            }
            catch (AppException ex)
            {
                return Result<PaymentExecutionResult>.Failure(ex.ErrorCode, ex.Message, ex.StatusCode);
            }
            catch (DbUpdateConcurrencyException)
            {
                return HttpErrors.Conflict<PaymentExecutionResult>(
                    "WALLET_CONFLICT",
                    "Số dư ví vừa được cập nhật. Vui lòng thử lại.");
            }
        }

        return Result<PaymentExecutionResult>.Success(
            new PaymentExecutionResult(PaymentStatus.Paid, null));
    }

    public Task<string?> CreatePaymentUrlAsync(Order order, HttpContext httpContext)
    {
        return Task.FromResult<string?>(null);
    }

    public Task<Result> ProcessCallbackAsync(IQueryCollection query, CancellationToken ct = default)
    {
        return Task.FromResult(Result.Success());
    }
}
