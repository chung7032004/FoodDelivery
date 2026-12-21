using FoodDelivery.Entities;

namespace FoodDelivery.Repositories.Interfaces
{
    public interface IShipperRepository
    {
        Task<OrderDetail?> GetOrderDetailByIdAsync(Guid orderId);
        void UpdateOrderDetail(OrderDetail orderDetail);
        Task AddStatusHistoryAsync(OrderStatusHistory history);
        Task<bool> SaveChangesAsync();
        Task<(List<Shipper> Items, int TotalCount)> GetAllShippersAsync(int page, int pageSize);
        Task<(List<Shipper> Items, int TotalCount)> GetPendingApplicationsAsync(int page, int pageSize);
        Task<Shipper?> GetShipperByIdAsync(Guid userId);
        Task<Shipper?> GetShipperByRecordIdAsync(Guid shipperId);
        Task<List<OrderStatusHistory>> GetShipperHistoryAsync(Guid userId);
        Task<List<OrderDetail>> GetShipperCompletedOrdersAsync(Guid shipperId);
        Task<List<OrderDetail>> GetAvailableOrdersAsync();
        Task<int> TryAssignAvailableOrderAsync(Guid orderId, Guid shipperId, DateTime assignedAt);
        Task AddShipperAsync(Shipper shipper);
        Task<decimal> GetTodayEarningsAsync(Guid shipperId);
        Task<decimal> GetTotalEarningsAsync(Guid shipperId);
        Task AddUserRoleAsync(UserRole userRole);
        Task<List<OrderDetail>> GetOrdersByShipperAsync(Guid shipperId);
        Task<bool> HasShipperRecordAsync(Guid userId);
        Task<bool> HasActiveOrderAsync(Guid shipperId, CancellationToken cancellationToken = default);
        Task<List<Guid>> GetAvailableShipperUserIdsAsync(Guid? excludedCustomerId = null, CancellationToken cancellationToken = default);
        Task<Guid?> GetUserIdByShipperIdAsync(Guid shipperId, CancellationToken cancellationToken = default);
        Task<int> ReleaseAssignedOrderAsync(
            Guid orderId,
            Guid shipperId,
            DateTime releasedAt,
            string reason,
            CancellationToken cancellationToken = default);
        Task<Guid?> FindFirstEligibleShipperIdAsync(Guid orderId, CancellationToken cancellationToken = default);
        Task<Guid?> FindNearestEligibleShipperIdAsync(
            Guid orderId,
            Guid restaurantId,
            DateTime utcNow,
            CancellationToken cancellationToken = default);
        Task AddDispatchRejectionAsync(
            OrderDispatchRejection rejection,
            CancellationToken cancellationToken = default);
    }
}
        