using FoodDelivery.DTOs.Order;
using FoodDelivery.Entities;

namespace FoodDelivery.Repositories.Interfaces;
public interface IOrderRepository
{
    Task<List<OrderHistoryItemResponse>> GetMyOrderAsync(Guid customerId, int page, int pageSize);
    Task<Order?> GetOrderDetailAsync(Guid orderId);
    Task<Order?> GetOrderById(Guid orderId);
    Task<Order?> GetOrderForPaymentAsync(Guid orderId, CancellationToken cancellationToken = default);
    Task<(PaymentStatus? PaymentStatus, OrderStatus? Status)> GetPaymentStatusAsync(
        Guid orderId,
        CancellationToken cancellationToken = default);
    Task<(List<OrderAdminSummaryResponse> Items, int TotalCount)> GetAdminOrdersAsync(
        OrderFilterModel filter,
        int page,
        int pageSize);
    Task AddAsync(Order order);
    Task<int> GetTotalCountAsync(Guid customerId);
    Task AddOrderHistoryAsync(OrderStatusHistory orderStatusHistory);
}