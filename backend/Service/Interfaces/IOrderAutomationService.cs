using FoodDelivery.Common;
using FoodDelivery.DTOs.Tracking;

namespace FoodDelivery.Service.Interfaces;

public record OrderAutomationRunSummary(
    int ExpiredVnPayCancelledCount,
    int OffersSentCount,
    int ExpiredOffersRolledOverCount,
    int DispatchTimedOutCount);

public interface IOrderAutomationService
{
    Task<int> CancelExpiredUnpaidVnPayOrdersAsync(
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    Task<(int OffersSentCount, int ExpiredOffersRolledOverCount, int TimedOutCount)> ProcessSearchingOrdersAsync(
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    Task<OrderAutomationRunSummary> RunCycleAsync(
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    Task<Result<ShipperOrderOfferDto?>> GetCurrentOfferForShipperAsync(
        Guid shipperUserId,
        CancellationToken cancellationToken = default);

    Task<Result> AcceptOfferAsync(
        Guid orderId,
        Guid shipperUserId,
        CancellationToken cancellationToken = default);

    Task<Result> RejectOfferAsync(
        Guid orderId,
        Guid shipperUserId,
        string? reason,
        CancellationToken cancellationToken = default);

    Task<Result> RetryDispatchAsync(
        Guid orderId,
        Guid actorUserId,
        List<string> roles,
        CancellationToken cancellationToken = default);

    Task<bool> TryOfferOrderImmediatelyAsync(
        Guid orderId,
        CancellationToken cancellationToken = default);
}
