using FoodDelivery.DTOs.Staff;
using FoodDelivery.DTOs.Review;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FoodDelivery.Repositories.Implements;

public class StaffRepository : IStaffRepository
{
    private readonly FoodContext _context;
    private readonly ILogger<StaffRepository> _logger;

    public StaffRepository(FoodContext context, ILogger<StaffRepository>? logger = null)
    {
        _context = context;
        _logger = logger ?? NullLogger<StaffRepository>.Instance;
    }

    public async Task<Staff?> GetStaffByUserId(Guid userId)
    {
        return await _context.Staff
            .Include(s => s.User)
            .Include(s => s.Restaurant)
            .FirstOrDefaultAsync(s => s.UserId == userId && s.IsActive);
    }

    public async Task<List<OrderDto>> GetOrdersByRestaurant(Guid restaurantId)
    {
        var today = DateTime.UtcNow.Date;
        var orders = await _context.Orders
            .Include(o => o.OrderDetail)
            .Include(o => o.OrderItems)
            .Include(o => o.Customer)
                 .Where(o => o.OrderDetail != null
                     && o.RestaurantId == restaurantId
                     && o.CreatedAt >= today
                     && o.CreatedAt < today.AddDays(1)
                     && !(o.OrderDetail.PaymentMethod == PaymentMethod.VnPay
                         && o.OrderDetail.PaymentStatus == PaymentStatus.Unpaid
                         && o.OrderDetail.Status == OrderStatus.Pending))
            .AsNoTracking()
            .Select(o => new OrderDto
            {
                Id = o.Id,
                OrderNumber = o.OrderCode,
                CustomerName = o.Customer!.FullName ?? "Unknown",
                CustomerPhone = o.Customer.Phone ?? "",
                ShipperName = o.OrderDetail!.Shipper == null ? null : o.OrderDetail.Shipper.User.FullName,
                ShipperPhone = o.OrderDetail.Shipper == null ? null : o.OrderDetail.Shipper.User.Phone,
                ShipperVehicleType = o.OrderDetail.Shipper == null ? null : o.OrderDetail.Shipper.VehicleType,
                ShipperVehiclePlate = o.OrderDetail.Shipper == null ? null : o.OrderDetail.Shipper.VehiclePlate,
                TotalAmount = o.Subtotal,
                Status = (int)(o.OrderDetail!.Status),
                DispatchStatus = o.OrderDetail.DispatchStatus.ToString(),
                PrepMinutes = o.OrderDetail.PrepMinutes,
                CreatedAt = o.CreatedAt,
                Items = o.OrderItems!.Select(oi => new OrderItemDto
                {
                    ProductId = oi.ProductId,
                    ProductName = oi.ProductName,
                    Quantity = oi.Quantity,
                    Price = oi.UnitPrice
                }).ToList()
            })
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync();

        return orders;
    }

    public async Task<List<OrderDto>> GetPendingOrdersByRestaurant(Guid restaurantId)
    {
        // Include all active and delivery stages in the restaurant's order workspace.
        return await _context.Orders
            .Include(o => o.OrderDetail)
            .Include(o => o.OrderItems)
            .Include(o => o.Customer)
                 .Where(o => o.OrderDetail != null &&
                     o.RestaurantId == restaurantId &&
                     !(o.OrderDetail.PaymentMethod == PaymentMethod.VnPay
                         && o.OrderDetail.PaymentStatus == PaymentStatus.Unpaid
                         && o.OrderDetail.Status == OrderStatus.Pending) &&
                     (o.OrderDetail.Status == OrderStatus.Pending ||
                    o.OrderDetail.Status == OrderStatus.WaitingCustomerDecision ||
                     o.OrderDetail.Status == OrderStatus.Confirmed ||
                     o.OrderDetail.Status == OrderStatus.Preparing ||
                     o.OrderDetail.Status == OrderStatus.ReadyForPickup ||
                     o.OrderDetail.Status == OrderStatus.Shipping))
            .AsNoTracking()
            .Select(o => new OrderDto
            {
                Id = o.Id,
                OrderNumber = o.OrderCode,
                CustomerName = o.Customer!.FullName ?? "Unknown",
                CustomerPhone = o.Customer.Phone ?? "",
                ShipperName = o.OrderDetail!.Shipper == null ? null : o.OrderDetail.Shipper.User.FullName,
                ShipperPhone = o.OrderDetail.Shipper == null ? null : o.OrderDetail.Shipper.User.Phone,
                ShipperVehicleType = o.OrderDetail.Shipper == null ? null : o.OrderDetail.Shipper.VehicleType,
                ShipperVehiclePlate = o.OrderDetail.Shipper == null ? null : o.OrderDetail.Shipper.VehiclePlate,
                TotalAmount = o.Subtotal,
                Status = (int)(o.OrderDetail!.Status),
                DispatchStatus = o.OrderDetail.DispatchStatus.ToString(),
                PrepMinutes = o.OrderDetail.PrepMinutes,
                CreatedAt = o.CreatedAt,
                Items = o.OrderItems!.Select(oi => new OrderItemDto
                {
                    ProductId = oi.ProductId,
                    ProductName = oi.ProductName,
                    Quantity = oi.Quantity,
                    Price = oi.UnitPrice
                }).ToList()
            })
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync();
    }

    public async Task<OrderDto?> GetOrderDetails(Guid orderId, Guid restaurantId)
    {
        return await _context.Orders
                .Where(o => o.Id == orderId && o.RestaurantId == restaurantId)
            .Include(o => o.OrderDetail)
            .Include(o => o.OrderItems)
            .Include(o => o.Customer)
            .AsNoTracking()
            .Select(o => new OrderDto
            {
                Id = o.Id,
                OrderNumber = o.OrderCode,
                CustomerName = o.Customer!.FullName ?? "Unknown",
                CustomerPhone = o.Customer.Phone ?? "",
                ShipperName = o.OrderDetail!.Shipper == null ? null : o.OrderDetail.Shipper.User.FullName,
                ShipperPhone = o.OrderDetail.Shipper == null ? null : o.OrderDetail.Shipper.User.Phone,
                ShipperVehicleType = o.OrderDetail.Shipper == null ? null : o.OrderDetail.Shipper.VehicleType,
                ShipperVehiclePlate = o.OrderDetail.Shipper == null ? null : o.OrderDetail.Shipper.VehiclePlate,
                TotalAmount = o.Subtotal,
                Status = (int)(o.OrderDetail!.Status),
                DispatchStatus = o.OrderDetail.DispatchStatus.ToString(),
                PrepMinutes = o.OrderDetail.PrepMinutes,
                CreatedAt = o.CreatedAt,
                Items = o.OrderItems!.Select(oi => new OrderItemDto
                {
                    ProductId = oi.ProductId,
                    ProductName = oi.ProductName,
                    Quantity = oi.Quantity,
                    Price = oi.UnitPrice
                }).ToList()
            })
            .FirstOrDefaultAsync();
    }

    public async Task<bool> UpdateOrderStatusAsync(Guid orderId, Guid restaurantId, int newStatus)
    {
        var order = await _context.Orders
            .Include(o => o.OrderDetail)
                .FirstOrDefaultAsync(o => o.Id == orderId && o.RestaurantId == restaurantId);
        
        if (order?.OrderDetail == null) return false;

        order.OrderDetail.Status = (OrderStatus)newStatus;
        order.OrderDetail.EstimatedDeliveryTime = DateTime.UtcNow.AddMinutes(30);
        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<Staff?> GetStaffByRestaurantIdAsync(Guid restaurantId)
    {
        return await _context.Staff
            .Include(s => s.User)
            .FirstOrDefaultAsync(s => s.RestaurantId == restaurantId && s.IsActive);
    }

    public async Task<bool> ReportOrderIssueAsync(Guid orderId, Guid restaurantId, string issueDescription, string issueType)
    {
        try
        {
            _logger.LogInformation(
                "Reporting order issue for OrderId={OrderId}, RestaurantId={RestaurantId}, IssueType={IssueType}",
                orderId,
                restaurantId,
                issueType);
            
            var order = await _context.Orders.FirstOrDefaultAsync(o => o.Id == orderId && o.RestaurantId == restaurantId);
            if (order == null)
            {
                _logger.LogWarning(
                    "Order not found when reporting issue: OrderId={OrderId}, RestaurantId={RestaurantId}",
                    orderId,
                    restaurantId);
                return false;
            }

            // Get all admins
            var admins = await _context.Users
                .Include(u => u.UserRoles)
                .Where(u => u.UserRoles.Any(ur => ur.Role!.Name == "Admin"))
                .ToListAsync();

            // Get all active staff members (to notify them as well)
            var staffMembers = await _context.Staff
                .Include(s => s.User)
                .Where(s => s.IsActive)
                .ToListAsync();

            if (admins.Count == 0 && staffMembers.Count == 0)
            {
                _logger.LogWarning(
                    "No admin or active staff recipients found for OrderId={OrderId}, OrderCode={OrderCode}",
                    orderId,
                    order.OrderCode);
                return false;
            }

            // Convert issue type to Vietnamese
            var issueTypeVi = ConvertIssueTypeToVietnamese(issueType);

            // Send notifications to admins
            foreach (var admin in admins)
            {
                var notification = new Notification
                {
                    Id = Guid.NewGuid(),
                    UserId = admin.Id,
                    Title = $"Vấn đề đơn hàng {order.OrderCode}",
                    Message = $"Loại vấn đề: {issueTypeVi}\nMô tả: {issueDescription}",
                    Type = NotificationType.SYSTEM,
                    RelatedOrderId = orderId,
                    Link = $"/admin/orders/{orderId}",
                    CreatedAt = DateTime.UtcNow,
                    IsRead = false
                };
                _context.Notifications.Add(notification);
            }

            // Send notifications to staff members
            foreach (var staff in staffMembers)
            {
                var notification = new Notification
                {
                    Id = Guid.NewGuid(),
                    UserId = staff.UserId,
                    Title = $"Vấn đề đơn hàng {order.OrderCode}",
                    Message = $"Loại vấn đề: {issueTypeVi}\nMô tả: {issueDescription}",
                    Type = NotificationType.SYSTEM,
                    RelatedOrderId = orderId,
                    Link = $"/admin/orders/{orderId}",
                    CreatedAt = DateTime.UtcNow,
                    IsRead = false
                };
                _context.Notifications.Add(notification);
            }

            var result = await _context.SaveChangesAsync();
            _logger.LogInformation(
                "Reported order issue for OrderId={OrderId}, OrderCode={OrderCode}, AdminRecipients={AdminCount}, StaffRecipients={StaffCount}, RowsAffected={RowsAffected}",
                orderId,
                order.OrderCode,
                admins.Count,
                staffMembers.Count,
                result);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to report order issue for OrderId={OrderId}, RestaurantId={RestaurantId}",
                orderId,
                restaurantId);
            return false;
        }
    }

    private string ConvertIssueTypeToVietnamese(string issueType)
    {
        return issueType switch
        {
            "OutOfStock" => "Hết hàng",
            "Damaged" => "Hỏng hàng",
            "Wrong" => "Sai đơn",
            "Other" => "Khác",
            _ => issueType
        };
    }

    public async Task<List<OrderDto>> GetCompletedOrdersByRestaurant(Guid restaurantId, int days = 30)
    {
        // A non-positive range includes completed and cancelled orders from all time.
        var startDate = DateTime.UtcNow.AddDays(-days);
        
        var orders = await _context.Orders
            .Include(o => o.OrderDetail)
            .Include(o => o.OrderItems)
            .Include(o => o.Customer)
                 .Where(o => o.OrderDetail != null &&
                     o.RestaurantId == restaurantId &&
                     (o.OrderDetail.Status == OrderStatus.Completed ||
                    o.OrderDetail.Status == OrderStatus.Cancelled) &&
                   (days <= 0 || o.CreatedAt >= startDate))
            .AsNoTracking()
            .Select(o => new OrderDto
            {
                Id = o.Id,
                OrderNumber = o.OrderCode,
                CustomerName = o.Customer!.FullName ?? "Unknown",
                CustomerPhone = o.Customer.Phone ?? "",
                ShipperName = o.OrderDetail!.Shipper == null ? null : o.OrderDetail.Shipper.User.FullName,
                ShipperPhone = o.OrderDetail.Shipper == null ? null : o.OrderDetail.Shipper.User.Phone,
                ShipperVehicleType = o.OrderDetail.Shipper == null ? null : o.OrderDetail.Shipper.VehicleType,
                ShipperVehiclePlate = o.OrderDetail.Shipper == null ? null : o.OrderDetail.Shipper.VehiclePlate,
                TotalAmount = o.Subtotal,
                Status = (int)(o.OrderDetail!.Status),
                DispatchStatus = o.OrderDetail.DispatchStatus.ToString(),
                PrepMinutes = o.OrderDetail.PrepMinutes,
                CreatedAt = o.CreatedAt,
                Items = o.OrderItems!.Select(oi => new OrderItemDto
                {
                    ProductId = oi.ProductId,
                    ProductName = oi.ProductName,
                    Quantity = oi.Quantity,
                    Price = oi.UnitPrice
                }).ToList()
            })
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync();

                        return orders;
    }

    public async Task<List<RestaurantAnalyticsOrderDto>> GetCompletedOrderAnalyticsAsync(
        Guid restaurantId,
        DateTime fromUtc,
        DateTime toUtc)
    {
        return await _context.Orders
            .AsNoTracking()
            .Where(order => order.RestaurantId == restaurantId
                && order.OrderDetail.Status == OrderStatus.Completed
                && order.OrderDetail.ActualDeliveryTime >= fromUtc
                && order.OrderDetail.ActualDeliveryTime < toUtc)
            .Select(order => new RestaurantAnalyticsOrderDto
            {
                CompletedAt = order.OrderDetail.ActualDeliveryTime!.Value,
                Revenue = order.Subtotal,
                GrossProfit = order.OrderItems.Any(item => !item.IsRemoved && item.UnitCostSnapshot == null)
                    ? null
                    : order.OrderItems
                        .Where(item => !item.IsRemoved)
                        .Sum(item => (item.UnitPrice - item.UnitCostSnapshot!.Value) * item.Quantity)
            })
            .ToListAsync();
    }

    public async Task<List<ReviewDto>> GetRestaurantReviewsAsync(Guid restaurantId, int? rating = null)
    {
        // Get all reviews for products from orders related to this restaurant
        // Join Reviews -> OrderItems -> Orders to filter by restaurant's orders
        var query = _context.Reviews
            .AsNoTracking()
            .Include(r => r.Customer)
            .Include(r => r.OrderItem)
            .ThenInclude(oi => oi.Order)
            .Include(r => r.Product)
            .Where(r => !r.IsHidden && r.OrderItem.Order.OrderDetail != null);

        // Filter by rating if provided
        if (rating.HasValue)
        {
            query = query.Where(r => r.Rating == rating.Value);
        }

        var reviews = await query
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new ReviewDto
            {
                Id = r.Id,
                CustomerId = r.CustomerId,
                CustomerName = r.Customer.FullName ?? "Unknown",
                CustomerAvatar = r.Customer.AvatarUrl ?? "",
                ProductName = r.Product.Name,
                OrderCode = r.OrderItem.Order.OrderCode,
                Rating = r.Rating,
                Comment = r.Comment,
                CreatedAt = r.CreatedAt,
                IsHidden = r.IsHidden
            })
            .ToListAsync();

        return reviews;
    }
    public async Task<bool> IsStaffOfRestaurantAsync(Guid userId, Guid restaurantId)
    {
        var staff = await _context.Staff
            .AnyAsync(s => s.UserId == userId && s.RestaurantId == restaurantId && s.IsActive);
        return staff;
    }

}
