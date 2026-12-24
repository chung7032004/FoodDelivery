using FoodDelivery.Common;
using FoodDelivery.Entities;

namespace FoodDelivery.Service.Interfaces.IPayment;

public sealed record PaymentExecutionResult(
    PaymentStatus PaymentStatus,
    string? PaymentUrl = null);

public interface IPaymentGateway
{
    PaymentMethod Method { get; }

    /// <summary>
    /// True for synchronous in-DB payment methods (such as internal Wallet)
    /// that require an active DB transaction and a persisted Order row before executing.
    /// </summary>
    bool RequiresTransaction => false;

    Task<Result<PaymentExecutionResult>> ExecuteAsync(
        Order order,
        HttpContext? httpContext,
        CancellationToken ct = default);

    Task<string?> CreatePaymentUrlAsync(Order order, HttpContext httpContext);
    Task<Result> ProcessCallbackAsync(IQueryCollection query, CancellationToken ct = default);
}
