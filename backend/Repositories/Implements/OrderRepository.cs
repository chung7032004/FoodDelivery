using FoodDelivery.Common;
using FoodDelivery.DTOs.Order;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Repositories.Implementations;
public class OrderRepository : IOrderRepository
{
    private readonly FoodContext _context;
    public OrderRepository (FoodContext context)
    {
        _context = context;
    }
    public async Task<List<OrderHistoryItemResponse>> GetMyOrderAsync(Guid customerId, int page, int pageSize)
    {
        return await _context.Orders
            .AsNoTracking()
            .Where(o=> o.CustomerId == customerId)
            .Include(o => o.OrderDetail)
            .OrderByDescending(o=>o.CreatedAt)
            .Skip((page-1)*pageSize)
            .Take(pageSize)
            .Select(o=> new OrderHistoryItemResponse
            {
                OrderId = o.Id,
                OrderCode = o.OrderCode,
                CreatedAt = o.CreatedAt,
                Subtotal = o.Subtotal,
                TotalAmount = o.TotalAmount,
                ShippingFee = o.ShippingFee,
                CurrentStatus = o.OrderDetail.Status,
                PaymentMethod = o.OrderDetail.PaymentMethod,
                PaymentStatus = o.OrderDetail.PaymentStatus,
                EstimatedDeliveryTime = o.OrderDetail.EstimatedDeliveryTime
            })
            .ToListAsync();
    }
    public async Task<Order?> GetOrderDetailAsync(Guid orderId)
    {
        return await _context.Orders
            .AsNoTracking()
            .Include(o=>o.Customer)
            .Include(o=>o.OrderDetail)
                .ThenInclude(od=>od.Shipper)
            .Include(o=>o.OrderDetail)
                .ThenInclude(od=>od.CancelledByUser)
            .Include(o=>o.OrderItems)
                .ThenInclude(orderItem => orderItem.Review)
            .Include(o => o.OrderItems)
                .ThenInclude(orderItem => orderItem.Modifiers)
            .Include(o=>o.OrderStatusHistories)
                .ThenInclude(h=>h.ChangeByUser)
            .FirstOrDefaultAsync(o=>orderId == o.Id);
    }
    public async Task<Order?> GetOrderById(Guid orderId)
    {
        return await _context.Orders
            .Include(o=>o.OrderDetail)
            .Include(o=>o.OrderItems)
            .Include(o => o.OrderStatusHistories)
            .FirstOrDefaultAsync(o=>o.Id == orderId);
    }

    public Task<Order?> GetOrderForPaymentAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        _context.Orders
            .Include(order => order.OrderDetail)
            .FirstOrDefaultAsync(order => order.Id == orderId, cancellationToken);

    public async Task<(PaymentStatus? PaymentStatus, OrderStatus? Status)> GetPaymentStatusAsync(
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        var detail = await _context.OrderDetails
            .AsNoTracking()
            .Where(orderDetail => orderDetail.OrderId == orderId)
            .Select(orderDetail => new { orderDetail.PaymentStatus, orderDetail.Status })
            .SingleOrDefaultAsync(cancellationToken);
        return detail is null ? (null, null) : (detail.PaymentStatus, detail.Status);
    }

    public async Task<(List<OrderAdminSummaryResponse> Items, int TotalCount)> GetAdminOrdersAsync(
        OrderFilterModel filter,
        int page,
        int pageSize)
    {
        var query = _context.Orders
            .AsNoTracking()
            .Include(order => order.Customer)
            .Include(order => order.OrderDetail)
            .AsQueryable();
        if (filter.Status.HasValue)
            query = query.Where(order => order.OrderDetail.Status == filter.Status.Value);
        if (!string.IsNullOrWhiteSpace(filter.SearchCode))
        {
            var search = $"%{filter.SearchCode.Trim()}%";
            query = query.Where(order =>
                EF.Functions.ILike(order.OrderCode, search)
                || EF.Functions.ILike(order.Customer.FullName, search));
        }
        if (filter.FromDate.HasValue)
        {
            var fromDateUtc = DateTime.SpecifyKind(filter.FromDate.Value, DateTimeKind.Utc);
            query = query.Where(order => order.CreatedAt >= fromDateUtc);
        }
        if (filter.ToDate.HasValue)
        {
            var toDateUtc = DateTime.SpecifyKind(filter.ToDate.Value, DateTimeKind.Utc)
                .AddDays(1).AddTicks(-1);
            query = query.Where(order => order.CreatedAt <= toDateUtc);
        }

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderByDescending(order => order.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(order => new OrderAdminSummaryResponse
            {
                Id = order.Id,
                OrderCode = order.OrderCode,
                CustomerName = order.Customer.FullName,
                TotalAmount = order.TotalAmount,
                Status = order.OrderDetail.Status,
                CreatedAt = order.CreatedAt,
                PaymentMethod = order.OrderDetail.PaymentMethod
            })
            .ToListAsync();
        return (items, totalCount);
    }
    public async Task AddAsync(Order order)
    {
        await _context.Orders.AddAsync(order);
    }
    public async Task<int> GetTotalCountAsync(Guid customerId)
    {
        return await _context.Orders.CountAsync(o=>o.CustomerId == customerId);
    }
    public async Task AddOrderHistoryAsync(OrderStatusHistory orderStatusHistory)
    {
        await _context.OrderStatusHistories.AddAsync(orderStatusHistory);
    }
}