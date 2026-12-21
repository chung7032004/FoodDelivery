using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Interfaces;

namespace FoodDelivery.Service.Implements.Shipping;

/// <summary>
/// Ưu tiên chọn tài xế ở gần nhà hàng nhất dựa trên tọa độ GPS trực tiếp (Haversine).
/// Nếu tài xế chưa chia sẻ GPS, tự động fallback theo số đơn đã giao ít nhất.
/// </summary>
public sealed class NearestShipperStrategy : IShipperAssignmentStrategy
{
    private readonly IShipperRepository _shipperRepository;

    public NearestShipperStrategy(IShipperRepository shipperRepository)
    {
        _shipperRepository = shipperRepository;
    }

    public Task<Guid?> FindShipperAsync(Guid orderId, Guid restaurantId) =>
        _shipperRepository.FindNearestEligibleShipperIdAsync(orderId, restaurantId, DateTime.UtcNow);
}
