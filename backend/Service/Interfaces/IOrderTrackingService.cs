using FoodDelivery.Common;
using FoodDelivery.DTOs.Tracking;

namespace FoodDelivery.Service.Interfaces;

public interface IOrderTrackingService
{
    Task<Result<OrderLiveLocationEvent?>> UpdateShipperLocationAsync(
        Guid shipperUserId,
        UpdateShipperLocationDto request,
        CancellationToken cancellationToken = default);

    Task<Result<OrderTrackingResponseDto>> GetOrderTrackingAsync(
        Guid userId,
        List<string> roles,
        Guid orderId,
        CancellationToken cancellationToken = default);
}
