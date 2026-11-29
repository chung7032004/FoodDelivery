using FoodDelivery.Service.Interfaces;
using FoodDelivery.Repositories.Interfaces;
namespace FoodDelivery.Service.Implements.Shipping;
public class FirstActiveShipperStrategy : IShipperAssignmentStrategy
{
    private readonly IShipperRepository _shipperRepository;
    public FirstActiveShipperStrategy(IShipperRepository shipperRepository) =>
        _shipperRepository = shipperRepository;

    public Task<Guid?> FindShipperAsync(Guid orderId, Guid restaurantId) =>
        _shipperRepository.FindFirstEligibleShipperIdAsync(orderId);
}