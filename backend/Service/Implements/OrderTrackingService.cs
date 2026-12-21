using FoodDelivery.Common;
using FoodDelivery.DTOs.Tracking;
using FoodDelivery.Service.Interfaces;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Service.Implements;

public sealed class OrderTrackingService : IOrderTrackingService
{
    public const string ShipperLocationUpdatedEvent = "ShipperLocationUpdated";

    private readonly FoodContext _context;
    private readonly IHubContext<NotificationHub> _hubContext;

    public OrderTrackingService(
        FoodContext context,
        IHubContext<NotificationHub> hubContext)
    {
        _context = context;
        _hubContext = hubContext;
    }

    public async Task<Result<OrderLiveLocationEvent?>> UpdateShipperLocationAsync(
        Guid shipperUserId,
        UpdateShipperLocationDto request,
        CancellationToken cancellationToken = default)
    {
        if (!double.IsFinite(request.Latitude)
            || request.Latitude < -90
            || request.Latitude > 90
            || !double.IsFinite(request.Longitude)
            || request.Longitude < -180
            || request.Longitude > 180)
        {
            return HttpErrors.BadRequest<OrderLiveLocationEvent?>(
                "INVALID_COORDINATES",
                "Tọa độ GPS không hợp lệ.");
        }

        var shipper = await _context.Shippers
            .Include(s => s.User)
            .FirstOrDefaultAsync(s => s.UserId == shipperUserId, cancellationToken);

        if (shipper is null || shipper.Status != ShipperStatus.Approved || !shipper.IsActive)
            return HttpErrors.Forbidden<OrderLiveLocationEvent?>(
                "SHIPPER_NOT_AVAILABLE",
                "Tài khoản shipper không hoạt động.");

        var now = DateTime.UtcNow;
        shipper.CurrentLatitude = request.Latitude;
        shipper.CurrentLongitude = request.Longitude;
        shipper.LastLocationUpdatedAt = now;
        shipper.UpdatedAt = now;
        await _context.SaveChangesAsync(cancellationToken);

        var activeOrder = await _context.OrderDetails
            .AsNoTracking()
            .Include(od => od.Order)
            .Where(od => od.ShipperId == shipper.Id
                && od.Status != OrderStatus.Completed
                && od.Status != OrderStatus.Cancelled)
            .OrderByDescending(od => od.ShipperAssignedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (activeOrder is null)
            return Result<OrderLiveLocationEvent?>.Success(null);

        var payload = new OrderLiveLocationEvent
        {
            OrderId = activeOrder.OrderId,
            ShipperId = shipper.Id,
            ShipperName = shipper.User?.FullName ?? "Tài xế",
            VehicleType = shipper.VehicleType,
            VehiclePlate = shipper.VehiclePlate,
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            UpdatedAt = now
        };

        await _hubContext.Clients
            .Group(NotificationHub.GetOrderTrackingGroup(activeOrder.OrderId))
            .SendAsync(ShipperLocationUpdatedEvent, payload, cancellationToken);

        return Result<OrderLiveLocationEvent?>.Success(payload);
    }

    public async Task<Result<OrderTrackingResponseDto>> GetOrderTrackingAsync(
        Guid userId,
        List<string> roles,
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        var order = await _context.Orders
            .AsNoTracking()
            .Include(o => o.Restaurant)
                .ThenInclude(r => r.Staff)
            .Include(o => o.OrderDetail)
                .ThenInclude(od => od.Shipper)
                    .ThenInclude(s => s!.User)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

        if (order?.OrderDetail is null)
            return HttpErrors.NotFound<OrderTrackingResponseDto>("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng.");

        var isAdmin = roles.Any(r => r.Equals("Admin", StringComparison.OrdinalIgnoreCase));
        var isAuthorized = isAdmin
            || order.CustomerId == userId
            || order.Restaurant.OwnerId == userId
            || order.Restaurant.Staff.Any(s => s.UserId == userId && s.IsActive)
            || order.OrderDetail.Shipper?.UserId == userId;

        if (!isAuthorized)
            return HttpErrors.Forbidden<OrderTrackingResponseDto>(
                "FORBIDDEN",
                "Bạn không có quyền theo dõi đơn hàng này.");

        var shipper = order.OrderDetail.Shipper;

        return Result<OrderTrackingResponseDto>.Success(new OrderTrackingResponseDto
        {
            OrderId = order.Id,
            OrderCode = order.OrderCode,
            Status = order.OrderDetail.Status,
            DispatchStatus = order.OrderDetail.DispatchStatus,
            EstimatedDeliveryTime = order.OrderDetail.EstimatedDeliveryTime,
            RestaurantId = order.RestaurantId,
            RestaurantName = order.Restaurant.Name,
            RestaurantAddress = order.Restaurant.Address,
            RestaurantLatitude = order.Restaurant.Latitude,
            RestaurantLongitude = order.Restaurant.Longitude,
            ShippingAddress = order.ShippingAddress,
            ShippingLatitude = order.ShippingLatitude,
            ShippingLongitude = order.ShippingLongitude,
            ShipperId = shipper?.Id,
            ShipperName = shipper?.User?.FullName,
            ShipperPhone = shipper?.User?.Phone,
            ShipperVehicleType = shipper?.VehicleType,
            ShipperVehiclePlate = shipper?.VehiclePlate,
            ShipperLatitude = shipper?.CurrentLatitude,
            ShipperLongitude = shipper?.CurrentLongitude,
            LastLocationUpdatedAt = shipper?.LastLocationUpdatedAt
        });
    }
}
