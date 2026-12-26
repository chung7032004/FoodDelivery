using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Repositories.Implements
{
    public class ShipperRepository : IShipperRepository
    {
        private readonly FoodContext _context;
        public ShipperRepository(FoodContext context) { _context = context; }

        public async Task<OrderDetail?> GetOrderDetailByIdAsync(Guid orderId) => 
            await _context.OrderDetails
                .Include(od => od.Order)
                    .ThenInclude(o => o.OrderItems)
                .Include(od => od.Order)
                    .ThenInclude(o => o.OrderStatusHistories)
                .Include(od => od.Order)
                    .ThenInclude(o => o.Customer)
                .FirstOrDefaultAsync(od => od.OrderId == orderId);

        public void UpdateOrderDetail(OrderDetail orderDetail) => _context.OrderDetails.Update(orderDetail);

        public async Task AddStatusHistoryAsync(OrderStatusHistory history) => await _context.OrderStatusHistories.AddAsync(history);

        public async Task<bool> SaveChangesAsync() => await _context.SaveChangesAsync() > 0;

        public async Task<(List<Shipper> Items, int TotalCount)> GetAllShippersAsync(int page, int pageSize)
        {
            var query = _context.Shippers
                .Where(s => s.User.UserRoles.Any(r => r.Role.Name == "Shipper"))
                .Include(s => s.User)
                .AsNoTracking();
            var totalCount = await query.CountAsync();
            var items = await query
                .OrderByDescending(s => s.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();
            return (items, totalCount);
        }
        public async Task<(List<Shipper> Items, int TotalCount)> GetPendingApplicationsAsync(int page, int pageSize)
        {
            var query = _context.Shippers
                .Include(s => s.User)
                .Where(s=> s.Status == ShipperStatus.Pending)
                .AsNoTracking();
            var totalCount = await query.CountAsync();
            var items = await query
                .OrderByDescending(s => s.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();
            return (items, totalCount);
        }
        public async Task<Shipper?> GetShipperByIdAsync(Guid userId)
        {
            return await _context.Shippers
                .FirstOrDefaultAsync(s => s.UserId == userId);
        }
        public async Task<Shipper?> GetShipperByRecordIdAsync(Guid shipperId)
        {
            return await _context.Shippers
                .FirstOrDefaultAsync(s => s.Id == shipperId);
        }
        public async Task<List<OrderDetail>> GetOrdersByShipperAsync(Guid shipperId)
        {
            return await _context.OrderDetails
                .Where(od => od.ShipperId == shipperId)
                .Include(od=> od.Order)
                    .ThenInclude(order => order.Customer)
                .Include(od => od.Order)
                    .ThenInclude(order => order.OrderStatusHistories)
                .ToListAsync();
        }
            
        public async Task<List<OrderStatusHistory>> GetShipperHistoryAsync(Guid userId) => 
            await _context.OrderStatusHistories
                .Include(h => h.Order)
                    .ThenInclude(o => o.Customer)
                .Where(h => h.ChangeByUserId == userId)
                .OrderByDescending(h => h.ChangedAt)
                .ToListAsync();

        public async Task<List<OrderDetail>> GetShipperCompletedOrdersAsync(Guid shipperId) =>
            await _context.OrderDetails
                .Where(od => od.ShipperId == shipperId && od.Status == OrderStatus.Completed)
                .Include(od => od.Order)
                    .ThenInclude(o => o.Customer)
                .OrderByDescending(od => od.Order.CreatedAt)
                .ToListAsync();

        public async Task<List<OrderDetail>> GetAvailableOrdersAsync()
        {
            return await _context.OrderDetails
                .Where(od => od.ShipperId == null
                    && od.DispatchStatus == DispatchStatus.Searching
                    && (od.Status == OrderStatus.Confirmed
                        || od.Status == OrderStatus.Preparing
                        || od.Status == OrderStatus.ReadyForPickup))
                .Include(od => od.Order)
                    .ThenInclude(o => o.Customer)
                .OrderByDescending(od => od.Order.CreatedAt)
                .ToListAsync();
        }

        public async Task<int> TryAssignAvailableOrderAsync(Guid orderId, Guid shipperId, DateTime assignedAt)
        {
            if (_context.Database.CurrentTransaction == null)
            {
                await using var transaction = await _context.Database.BeginTransactionAsync();
                var assigned = await TryAssignAvailableOrderInTransactionAsync(orderId, shipperId, assignedAt);
                await transaction.CommitAsync();
                return assigned;
            }

            return await TryAssignAvailableOrderInTransactionAsync(orderId, shipperId, assignedAt);
        }

        private async Task<int> TryAssignAvailableOrderInTransactionAsync(
            Guid orderId,
            Guid shipperId,
            DateTime assignedAt)
        {
            // Serialize claims per shipper until the surrounding transaction commits (PostgreSQL).
            if (_context.Database.IsNpgsql())
            {
                await _context.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT pg_advisory_xact_lock(hashtext({shipperId.ToString()}))");
            }

            var hasActiveAssignment = await _context.OrderDetails.AnyAsync(detail =>
                detail.ShipperId == shipperId
                && detail.Status != OrderStatus.Completed
                && detail.Status != OrderStatus.Cancelled);
            if (hasActiveAssignment)
                return 0;

            return await _context.OrderDetails
                .Where(detail => detail.OrderId == orderId
                    && detail.ShipperId == null
                    && detail.DispatchStatus == DispatchStatus.Searching
                    && (detail.OfferedToShipperId == null
                        || detail.OfferedToShipperId == shipperId
                        || detail.OfferExpiresAt == null
                        || detail.OfferExpiresAt <= assignedAt)
                    && !_context.Shippers.Any(shipper =>
                        shipper.Id == shipperId
                        && shipper.UserId == detail.Order.CustomerId)
                    && (detail.Status == OrderStatus.Confirmed
                        || detail.Status == OrderStatus.Preparing
                        || detail.Status == OrderStatus.ReadyForPickup))
                .ExecuteUpdateAsync(updates => updates
                    .SetProperty(detail => detail.ShipperId, shipperId)
                    .SetProperty(detail => detail.DispatchStatus, DispatchStatus.Assigned)
                    .SetProperty(detail => detail.ShipperAssignedAt, assignedAt)
                    .SetProperty(detail => detail.OfferedToShipperId, (Guid?)null)
                    .SetProperty(detail => detail.OfferExpiresAt, (DateTime?)null));
        }

        public async Task<decimal> GetTodayEarningsAsync(Guid shipperId)
        {
            var today = DateTime.UtcNow.Date;
            return await _context.OrderDetails
                .Where(od => od.ShipperId == shipperId 
                    && od.Status == OrderStatus.Completed
                    && od.ActualDeliveryTime >= today
                    && od.ActualDeliveryTime < today.AddDays(1))
                .SumAsync(od => od.Order.ShippingFee);
        }

        public async Task<decimal> GetTotalEarningsAsync(Guid shipperId)
        {
            return await _context.OrderDetails
                .Where(od => od.ShipperId == shipperId && od.Status == OrderStatus.Completed)
                .SumAsync(od => od.Order.ShippingFee);
        }
        public async Task AddShipperAsync(Shipper shipper) => await _context.Shippers.AddAsync(shipper);
        public async Task AddUserRoleAsync(UserRole userRole) => await _context.UserRoles.AddAsync(userRole);
        public async Task<bool> HasShipperRecordAsync(Guid userId)
        {
            return await _context.Shippers.AnyAsync(s => s.UserId == userId);
        }

        public Task<bool> HasActiveOrderAsync(Guid shipperId, CancellationToken cancellationToken = default) =>
            _context.OrderDetails.AnyAsync(detail =>
                detail.ShipperId == shipperId
                    && detail.Status != OrderStatus.Completed
                    && detail.Status != OrderStatus.Cancelled,
                cancellationToken);

        public async Task<List<Guid>> GetAvailableShipperUserIdsAsync(
            Guid? excludedCustomerId = null,
            CancellationToken cancellationToken = default) =>
            await _context.Shippers
                .Where(shipper => shipper.Status == ShipperStatus.Approved
                    && shipper.IsActive
                    && shipper.IsAvailable
                    && shipper.User.IsActive
                    && (!excludedCustomerId.HasValue || shipper.UserId != excludedCustomerId.Value)
                    && !_context.OrderDetails.Any(activeOrder =>
                        activeOrder.ShipperId == shipper.Id
                        && activeOrder.Status != OrderStatus.Completed
                        && activeOrder.Status != OrderStatus.Cancelled))
                .Select(shipper => shipper.UserId)
                .ToListAsync(cancellationToken);

        public Task<Guid?> GetUserIdByShipperIdAsync(
            Guid shipperId,
            CancellationToken cancellationToken = default) =>
            _context.Shippers
                .Where(shipper => shipper.Id == shipperId)
                .Select(shipper => (Guid?)shipper.UserId)
                .FirstOrDefaultAsync(cancellationToken);

        public Task<int> ReleaseAssignedOrderAsync(
            Guid orderId,
            Guid shipperId,
            DateTime releasedAt,
            string reason,
            CancellationToken cancellationToken = default) =>
            _context.OrderDetails
                .Where(detail => detail.OrderId == orderId
                    && detail.ShipperId == shipperId
                    && (detail.Status == OrderStatus.Confirmed
                        || detail.Status == OrderStatus.Preparing
                        || detail.Status == OrderStatus.ReadyForPickup)
                    && detail.DispatchStatus == DispatchStatus.Assigned)
                .ExecuteUpdateAsync(updates => updates
                    .SetProperty(detail => detail.ShipperId, (Guid?)null)
                    .SetProperty(detail => detail.ShipperAssignedAt, (DateTime?)null)
                    .SetProperty(detail => detail.DispatchStatus, DispatchStatus.Searching)
                    .SetProperty(detail => detail.DispatchStartedAt, releasedAt)
                    .SetProperty(detail => detail.ShipperReleaseCount, detail => detail.ShipperReleaseCount + 1)
                    .SetProperty(detail => detail.LastShipperReleaseReason, reason), cancellationToken);

        public async Task<Guid?> FindFirstEligibleShipperIdAsync(
            Guid orderId,
            CancellationToken cancellationToken = default)
        {
            var utcNow = DateTime.UtcNow;
            var customerId = await _context.Orders
                .Where(order => order.Id == orderId)
                .Select(order => (Guid?)order.CustomerId)
                .FirstOrDefaultAsync(cancellationToken);
            if (customerId is null)
                return null;

            return await _context.Shippers
                .Where(shipper => shipper.UserId != customerId.Value
                    && shipper.Status == ShipperStatus.Approved
                    && shipper.IsActive
                    && shipper.IsAvailable
                    && shipper.User.IsActive
                    && !_context.OrderDetails.Any(activeOrder =>
                        activeOrder.ShipperId == shipper.Id
                        && activeOrder.Status != OrderStatus.Completed
                        && activeOrder.Status != OrderStatus.Cancelled)
                    && !_context.OrderDetails.Any(offeredOrder =>
                        offeredOrder.OfferedToShipperId == shipper.Id
                        && offeredOrder.OfferExpiresAt != null
                        && offeredOrder.OfferExpiresAt > utcNow)
                    && !_context.OrderDispatchRejections.Any(rejection =>
                        rejection.OrderId == orderId
                        && rejection.ShipperId == shipper.Id))
                .OrderBy(shipper => shipper.TotalDeliveredOrders)
                .ThenBy(shipper => shipper.UpdatedAt ?? shipper.CreatedAt)
                .Select(shipper => (Guid?)shipper.Id)
                .FirstOrDefaultAsync(cancellationToken);
        }

        public async Task<Guid?> FindNearestEligibleShipperIdAsync(
            Guid orderId,
            Guid restaurantId,
            DateTime utcNow,
            CancellationToken cancellationToken = default)
        {
            var orderInfo = await _context.Orders
                .AsNoTracking()
                .Where(order => order.Id == orderId)
                .Select(order => new
                {
                    order.CustomerId,
                    order.TotalAmount,
                    order.ShippingFee,
                    PaymentMethod = order.OrderDetail != null ? order.OrderDetail.PaymentMethod : PaymentMethod.Cash
                })
                .FirstOrDefaultAsync(cancellationToken);
            if (orderInfo is null)
                return null;

            decimal? requiredMinBalanceForCod = null;
            if (orderInfo.PaymentMethod == PaymentMethod.Cash)
            {
                var treasury = await _context.PlatformWallets
                    .AsNoTracking()
                    .Where(w => w.Code == PlatformWallet.SystemWalletCode)
                    .Select(w => new { w.ShipperCodCreditLimit, w.ShipperCommissionRate })
                    .FirstOrDefaultAsync(cancellationToken);

                var creditLimit = Math.Max(0m, treasury?.ShipperCodCreditLimit ?? 200_000m);
                var shipperCommissionRate = Math.Clamp(treasury?.ShipperCommissionRate ?? 0.20m, 0m, 0.50m);
                var shipperCommission = Math.Round(orderInfo.ShippingFee * shipperCommissionRate, 0, MidpointRounding.AwayFromZero);
                var shipperNet = Math.Max(0m, orderInfo.ShippingFee - shipperCommission);
                var expectedCodDeduction = Math.Max(0m, orderInfo.TotalAmount - shipperNet);
                requiredMinBalanceForCod = expectedCodDeduction - creditLimit;
            }

            var restaurantCoords = await _context.Restaurants
                .AsNoTracking()
                .Where(r => r.Id == restaurantId)
                .Select(r => new { r.Latitude, r.Longitude })
                .FirstOrDefaultAsync(cancellationToken);

            var candidates = await _context.Shippers
                .AsNoTracking()
                .Where(shipper => shipper.UserId != orderInfo.CustomerId
                    && shipper.Status == ShipperStatus.Approved
                    && shipper.IsActive
                    && shipper.IsAvailable
                    && shipper.User.IsActive
                    && !_context.OrderDetails.Any(activeOrder =>
                        activeOrder.ShipperId == shipper.Id
                        && activeOrder.Status != OrderStatus.Completed
                        && activeOrder.Status != OrderStatus.Cancelled)
                    && !_context.OrderDetails.Any(offeredOrder =>
                        offeredOrder.OfferedToShipperId == shipper.Id
                        && offeredOrder.OfferExpiresAt != null
                        && offeredOrder.OfferExpiresAt > utcNow)
                    && !_context.OrderDispatchRejections.Any(rejection =>
                        rejection.OrderId == orderId
                        && rejection.ShipperId == shipper.Id))
                .Select(shipper => new
                {
                    shipper.Id,
                    shipper.CurrentLatitude,
                    shipper.CurrentLongitude,
                    shipper.TotalDeliveredOrders,
                    LastActivity = shipper.UpdatedAt ?? shipper.CreatedAt,
                    WalletBalance = _context.Wallets
                        .Where(w => w.UserId == shipper.UserId)
                        .Select(w => (decimal?)w.Balance)
                        .FirstOrDefault() ?? 0m
                })
                .ToListAsync(cancellationToken);

            if (requiredMinBalanceForCod.HasValue)
            {
                candidates = candidates
                    .Where(c => c.WalletBalance >= requiredMinBalanceForCod.Value)
                    .ToList();
            }

            if (candidates.Count == 0)
                return null;

            var hasRestaurantCoords = restaurantCoords is not null
                && HasValidCoordinates(restaurantCoords.Latitude, restaurantCoords.Longitude);

            return candidates
                .OrderBy(c => hasRestaurantCoords && HasValidCoordinates(c.CurrentLatitude, c.CurrentLongitude) ? 0 : 1)
                .ThenBy(c => hasRestaurantCoords && HasValidCoordinates(c.CurrentLatitude, c.CurrentLongitude)
                    ? CalculateHaversineKm(
                        restaurantCoords!.Latitude,
                        restaurantCoords.Longitude,
                        c.CurrentLatitude!.Value,
                        c.CurrentLongitude!.Value)
                    : double.MaxValue)
                .ThenBy(c => c.TotalDeliveredOrders)
                .ThenBy(c => c.LastActivity)
                .Select(c => (Guid?)c.Id)
                .FirstOrDefault();
        }

        public async Task AddDispatchRejectionAsync(
            OrderDispatchRejection rejection,
            CancellationToken cancellationToken = default)
        {
            await _context.OrderDispatchRejections.AddAsync(rejection, cancellationToken);
        }

        private static bool HasValidCoordinates(double? lat, double? lng) =>
            lat.HasValue
            && lng.HasValue
            && double.IsFinite(lat.Value)
            && double.IsFinite(lng.Value)
            && (lat.Value != 0 || lng.Value != 0);

        private static double CalculateHaversineKm(double lat1, double lon1, double lat2, double lon2)
        {
            const double earthRadiusKm = 6371.0;
            var dLat = DegreesToRadians(lat2 - lat1);
            var dLon = DegreesToRadians(lon2 - lon1);
            var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                + Math.Cos(DegreesToRadians(lat1)) * Math.Cos(DegreesToRadians(lat2))
                * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
            return earthRadiusKm * c;
        }

        private static double DegreesToRadians(double deg) => deg * (Math.PI / 180.0);
    }
}