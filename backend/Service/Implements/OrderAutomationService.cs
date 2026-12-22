using FoodDelivery.Common;
using FoodDelivery.Common.Options;
using FoodDelivery.DTOs.Notification;
using FoodDelivery.DTOs.Tracking;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Interfaces;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FoodDelivery.Service.Implements;

public sealed class OrderAutomationService : IOrderAutomationService
{
    public const string OrderOfferReceivedEvent = "OrderOfferReceived";
    public const string OrderOfferExpiredEvent = "OrderOfferExpired";

    private readonly FoodContext _context;
    private readonly IShipperAssignmentStrategy _shipperAssignmentStrategy;
    private readonly IShipperRepository _shipperRepository;
    private readonly IRestaurantRepository _restaurantRepository;
    private readonly IUserRepository _userRepository;
    private readonly IStaffRepository _staffRepository;
    private readonly INotificationService _notificationService;
    private readonly IVoucherService _voucherService;
    private readonly IHubContext<NotificationHub> _hubContext;
    private readonly IUnitOfWork _unitOfWork;
    private readonly OrderAutomationOptions _options;
    private readonly ILogger<OrderAutomationService> _logger;
    private readonly IOrderChatService? _orderChatService;

    public OrderAutomationService(
        FoodContext context,
        IShipperAssignmentStrategy shipperAssignmentStrategy,
        IShipperRepository shipperRepository,
        IRestaurantRepository restaurantRepository,
        IUserRepository userRepository,
        IStaffRepository staffRepository,
        INotificationService notificationService,
        IVoucherService voucherService,
        IHubContext<NotificationHub> hubContext,
        IUnitOfWork unitOfWork,
        IOptions<OrderAutomationOptions> options,
        ILogger<OrderAutomationService> logger,
        IOrderChatService? orderChatService = null)
    {
        _context = context;
        _shipperAssignmentStrategy = shipperAssignmentStrategy;
        _shipperRepository = shipperRepository;
        _restaurantRepository = restaurantRepository;
        _userRepository = userRepository;
        _staffRepository = staffRepository;
        _notificationService = notificationService;
        _voucherService = voucherService;
        _hubContext = hubContext;
        _unitOfWork = unitOfWork;
        _options = options.Value;
        _logger = logger;
        _orderChatService = orderChatService;
    }

    public async Task<OrderAutomationRunSummary> RunCycleAsync(
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var cancelled = await CancelExpiredUnpaidVnPayOrdersAsync(utcNow, cancellationToken);
        var (offersSent, rolledOver, timedOut) = await ProcessSearchingOrdersAsync(utcNow, cancellationToken);
        return new OrderAutomationRunSummary(cancelled, offersSent, rolledOver, timedOut);
    }

    public async Task<int> CancelExpiredUnpaidVnPayOrdersAsync(
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var timeoutMinutes = Math.Max(1, _options.VnPayPaymentTimeoutMinutes);
        var cutoff = utcNow.AddMinutes(-timeoutMinutes);

        var expiredOrderIds = await _context.Orders
            .AsNoTracking()
            .Where(o => o.CreatedAt <= cutoff
                && o.OrderDetail != null
                && o.OrderDetail.Status == OrderStatus.Pending
                && o.OrderDetail.PaymentMethod == PaymentMethod.VnPay
                && o.OrderDetail.PaymentStatus == PaymentStatus.Unpaid)
            .Select(o => o.Id)
            .Take(50)
            .ToListAsync(cancellationToken);

        var cancelledCount = 0;

        foreach (var orderId in expiredOrderIds)
        {
            await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
            try
            {
                var order = await _context.Orders
                    .Include(o => o.OrderDetail)
                    .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

                if (order?.OrderDetail is null
                    || order.OrderDetail.Status != OrderStatus.Pending
                    || order.OrderDetail.PaymentMethod != PaymentMethod.VnPay
                    || order.OrderDetail.PaymentStatus != PaymentStatus.Unpaid)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    continue;
                }

                order.OrderDetail.Status = OrderStatus.Cancelled;
                order.OrderDetail.CancelReason =
                    $"Đơn hàng tự động hủy do quá hạn thanh toán VNPAY ({timeoutMinutes} phút).";
                order.UpdatedAt = utcNow;

                await _context.OrderStatusHistories.AddAsync(new OrderStatusHistory
                {
                    OrderId = order.Id,
                    Status = OrderStatus.Cancelled,
                    ActionBy = OrderActionBy.System,
                    ChangeByUserId = order.CustomerId,
                    ChangedAt = utcNow,
                    Note = order.OrderDetail.CancelReason
                }, cancellationToken);

                await _voucherService.ReleaseForOrderAsync(order.Id, cancellationToken);
                await _unitOfWork.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                cancelledCount++;

                if (_orderChatService is not null)
                    await _orderChatService.NotifyOrderStateChangedAsync(order.Id, OrderStatus.Cancelled, cancellationToken);

                await SafeNotifyAsync(order.CustomerId, new NotificationRequest
                {
                    Title = "Đơn hàng đã hết hạn thanh toán",
                    Message = $"Đơn #{order.OrderCode} đã tự động hủy do chưa hoàn tất thanh toán VNPAY trong {timeoutMinutes} phút.",
                    Type = (int)NotificationType.ORDER,
                    Link = "/account?tab=orders"
                });

                var restaurantRecipients = await _restaurantRepository.GetNotificationRecipientIdsAsync(
                    order.RestaurantId, cancellationToken);
                foreach (var recipientId in restaurantRecipients)
                {
                    await SafeNotifyAsync(recipientId, new NotificationRequest
                    {
                        Title = "Đơn hàng tự động hủy",
                        Message = $"Đơn #{order.OrderCode} bị hủy tự động do quá hạn thanh toán VNPAY.",
                        Type = (int)NotificationType.ORDER,
                        Link = "/restaurant/orders"
                    });
                }
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync(cancellationToken);
                _logger.LogWarning(ex, "Failed to auto-cancel expired VNPay order {OrderId}", orderId);
            }
        }

        return cancelledCount;
    }

    public async Task<(int OffersSentCount, int ExpiredOffersRolledOverCount, int TimedOutCount)> ProcessSearchingOrdersAsync(
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var offerStartDelay = TimeSpan.FromSeconds(Math.Max(0, _options.OfferStartDelaySeconds));
        var dispatchTimeout = TimeSpan.FromMinutes(Math.Max(1, _options.DispatchTimeoutMinutes));

        var searchingOrders = await _context.OrderDetails
            .AsNoTracking()
            .Include(od => od.Order)
                .ThenInclude(o => o.Restaurant)
            .Include(od => od.Order)
                .ThenInclude(o => o.Customer)
            .Where(od => od.DispatchStatus == DispatchStatus.Searching
                && od.ShipperId == null
                && (od.Status == OrderStatus.Confirmed
                    || od.Status == OrderStatus.Preparing
                    || od.Status == OrderStatus.ReadyForPickup))
            .OrderBy(od => od.DispatchStartedAt ?? od.Order.CreatedAt)
            .Take(50)
            .ToListAsync(cancellationToken);

        var offersSentCount = 0;
        var expiredOffersRolledOverCount = 0;
        var timedOutCount = 0;

        foreach (var item in searchingOrders)
        {
            var startedAt = item.DispatchStartedAt ?? item.Order.CreatedAt;
            var elapsed = utcNow - startedAt;

            // Step 1: Check existing offer
            if (item.OfferedToShipperId.HasValue)
            {
                if (item.OfferExpiresAt.HasValue && item.OfferExpiresAt.Value > utcNow)
                {
                    // Countdown still running for this shipper
                    continue;
                }

                // Offer expired -> record timeout rejection & notify shipper, then immediately roll over!
                var expired = await ExpireCurrentOfferAsync(
                    item.OrderId,
                    item.Order.OrderCode,
                    item.OfferedToShipperId.Value,
                    utcNow,
                    cancellationToken);

                if (expired)
                    expiredOffersRolledOverCount++;
            }

            // Step 2: Offer to the next nearest eligible shipper via IShipperAssignmentStrategy
            if (elapsed >= offerStartDelay)
            {
                var offered = await TrySendOfferToNextShipperAsync(
                    item.OrderId,
                    utcNow,
                    cancellationToken);

                if (offered)
                {
                    offersSentCount++;
                    continue;
                }
            }

            // Step 3: If no eligible shipper remains and overall dispatch timeout reached -> NoDriverFound
            if (elapsed >= dispatchTimeout)
            {
                var timedOut = await MarkNoDriverFoundAsync(
                    item.OrderId,
                    item.Order.OrderCode,
                    item.Order.CustomerId,
                    item.Order.RestaurantId,
                    utcNow,
                    cancellationToken);

                if (timedOut)
                    timedOutCount++;
            }
        }

        return (offersSentCount, expiredOffersRolledOverCount, timedOutCount);
    }

    public async Task<Result<ShipperOrderOfferDto?>> GetCurrentOfferForShipperAsync(
        Guid shipperUserId,
        CancellationToken cancellationToken = default)
    {
        var shipper = await _shipperRepository.GetShipperByIdAsync(shipperUserId);
        if (shipper is null || shipper.Status != ShipperStatus.Approved || !shipper.IsActive)
            return Result<ShipperOrderOfferDto?>.Success(null);

        var now = DateTime.UtcNow;
        var offeredDetail = await _context.OrderDetails
            .AsNoTracking()
            .Include(od => od.Order)
                .ThenInclude(o => o.Restaurant)
            .Include(od => od.Order)
                .ThenInclude(o => o.Customer)
            .Where(od => od.OfferedToShipperId == shipper.Id
                && od.ShipperId == null
                && od.DispatchStatus == DispatchStatus.Searching
                && od.OfferExpiresAt != null
                && od.OfferExpiresAt > now)
            .OrderBy(od => od.OfferExpiresAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (offeredDetail is null)
            return Result<ShipperOrderOfferDto?>.Success(null);

        var dto = BuildOfferDto(offeredDetail, shipper, now, offeredDetail.OfferExpiresAt!.Value);
        return Result<ShipperOrderOfferDto?>.Success(dto);
    }

    public async Task<Result> AcceptOfferAsync(
        Guid orderId,
        Guid shipperUserId,
        CancellationToken cancellationToken = default)
    {
        var shipper = await _shipperRepository.GetShipperByIdAsync(shipperUserId);
        if (shipper is null || shipper.Status != ShipperStatus.Approved || !shipper.IsActive || !shipper.IsAvailable)
            return HttpErrors.Forbidden("SHIPPER_NOT_AVAILABLE", "Hồ sơ shipper chưa sẵn sàng nhận đơn.");

        if (!await _userRepository.IsActiveAsync(shipperUserId, cancellationToken))
            return HttpErrors.Forbidden("SHIPPER_NOT_AVAILABLE", "Tài khoản shipper không hoạt động.");

        var now = DateTime.UtcNow;
        var detail = await _context.OrderDetails
            .Include(od => od.Order)
            .FirstOrDefaultAsync(od => od.OrderId == orderId, cancellationToken);

        if (detail?.Order is null)
            return HttpErrors.NotFound("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng.");

        if (detail.OfferedToShipperId != shipper.Id)
            return HttpErrors.Conflict("OFFER_NOT_AVAILABLE", "Lời mời nhận đơn này không còn dành cho bạn.");

        if (!detail.OfferExpiresAt.HasValue || detail.OfferExpiresAt.Value <= now)
            return HttpErrors.Conflict("OFFER_EXPIRED", "Lời mời nhận đơn đã hết thời gian 30 giây.");

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        var claimed = await _shipperRepository.TryAssignAvailableOrderAsync(orderId, shipper.Id, now);
        if (claimed == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            if (await _shipperRepository.HasActiveOrderAsync(shipper.Id, cancellationToken))
                return HttpErrors.BadRequest("SHIPPER_BUSY", "Bạn đang có đơn hàng khác cần xử lý.");
            return HttpErrors.Conflict("OFFER_NOT_AVAILABLE", "Đơn hàng không còn khả dụng.");
        }

        _context.Entry(detail).State = EntityState.Detached;

        await _context.OrderStatusHistories.AddAsync(new OrderStatusHistory
        {
            OrderId = orderId,
            Status = detail.Status,
            ActionBy = OrderActionBy.Shipper,
            ChangeByUserId = shipperUserId,
            ChangedAt = now,
            Note = OrderStatusHistory.ShipperAcceptedNote
        }, cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        if (_orderChatService is not null)
            await _orderChatService.NotifyOrderStateChangedAsync(orderId, detail.Status, cancellationToken);

        await SafeNotifyAsync(detail.Order.CustomerId, new NotificationRequest
        {
            Title = "Shipper đã nhận đơn",
            Message = $"Đơn #{detail.Order.OrderCode} đã có tài xế nhận giao. Bạn có thể theo dõi trực tiếp trên bản đồ.",
            Type = (int)NotificationType.DELIVERY,
            Link = "/account?tab=orders"
        });

        var restaurantRecipients = await _restaurantRepository.GetNotificationRecipientIdsAsync(
            detail.Order.RestaurantId, cancellationToken);
        foreach (var recipientId in restaurantRecipients)
        {
            await SafeNotifyAsync(recipientId, new NotificationRequest
            {
                Title = "Shipper đã nhận đơn",
                Message = $"Tài xế đã chấp nhận giao đơn #{detail.Order.OrderCode}.",
                Type = (int)NotificationType.DELIVERY,
                Link = "/restaurant/orders"
            });
        }

        return Result.Success();
    }

    public async Task<Result> RejectOfferAsync(
        Guid orderId,
        Guid shipperUserId,
        string? reason,
        CancellationToken cancellationToken = default)
    {
        var shipper = await _shipperRepository.GetShipperByIdAsync(shipperUserId);
        if (shipper is null)
            return HttpErrors.NotFound("SHIPPER_NOT_FOUND", "Không tìm thấy hồ sơ shipper.");

        var now = DateTime.UtcNow;
        var cleanReason = string.IsNullOrWhiteSpace(reason)
            ? "Tài xế từ chối lời mời nhận đơn."
            : reason.Trim();
        if (cleanReason.Length > 300)
            cleanReason = cleanReason[..300];

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        var detail = await _context.OrderDetails
            .Include(od => od.Order)
            .FirstOrDefaultAsync(od => od.OrderId == orderId, cancellationToken);

        if (detail?.Order is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return HttpErrors.NotFound("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng.");
        }

        if (detail.OfferedToShipperId != shipper.Id)
        {
            await transaction.RollbackAsync(cancellationToken);
            return HttpErrors.Conflict("OFFER_NOT_AVAILABLE", "Lời mời nhận đơn này không còn khả dụng.");
        }

        detail.OfferedToShipperId = null;
        detail.OfferExpiresAt = null;

        await _context.OrderDispatchRejections.AddAsync(new OrderDispatchRejection
        {
            OrderId = orderId,
            ShipperId = shipper.Id,
            Reason = cleanReason,
            IsTimeout = false,
            RejectedAt = now
        }, cancellationToken);

        await _context.OrderStatusHistories.AddAsync(new OrderStatusHistory
        {
            OrderId = orderId,
            Status = detail.Status,
            ActionBy = OrderActionBy.Shipper,
            ChangeByUserId = shipperUserId,
            ChangedAt = now,
            Note = $"Tài xế từ chối lời mời giao đơn ({cleanReason}). Hệ thống chuyển sang tài xế tiếp theo."
        }, cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        // Immediately jump to the next nearest eligible shipper without waiting for the polling timer!
        await TrySendOfferToNextShipperAsync(orderId, DateTime.UtcNow, cancellationToken);

        return Result.Success();
    }

    public async Task<Result> RetryDispatchAsync(
        Guid orderId,
        Guid actorUserId,
        List<string> roles,
        CancellationToken cancellationToken = default)
    {
        var order = await _context.Orders
            .Include(o => o.OrderDetail)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

        if (order?.OrderDetail is null)
            return HttpErrors.NotFound("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng.");

        var isAdmin = roles.Any(r => r.Equals("Admin", StringComparison.OrdinalIgnoreCase));
        if (!isAdmin)
        {
            var isOwner = await _context.Restaurants
                .AnyAsync(r => r.Id == order.RestaurantId && r.OwnerId == actorUserId, cancellationToken);
            var isStaff = await _staffRepository.IsStaffOfRestaurantAsync(actorUserId, order.RestaurantId);
            if (!isOwner && !isStaff)
                return HttpErrors.Forbidden("FORBIDDEN", "Bạn không có quyền điều phối lại đơn hàng này.");
        }

        if (order.OrderDetail.ShipperId.HasValue)
            return HttpErrors.BadRequest("SHIPPER_ALREADY_ASSIGNED", "Đơn hàng đã có tài xế nhận.");

        if (order.OrderDetail.Status is not (OrderStatus.Confirmed or OrderStatus.Preparing or OrderStatus.ReadyForPickup))
            return HttpErrors.BadRequest("INVALID_STATUS", "Trạng thái đơn hàng hiện tại không thể tìm tài xế.");

        var now = DateTime.UtcNow;
        order.OrderDetail.DispatchStatus = DispatchStatus.Searching;
        order.OrderDetail.DispatchStartedAt = now;
        order.OrderDetail.OfferedToShipperId = null;
        order.OrderDetail.OfferExpiresAt = null;

        // Clear prior rejections so shippers can receive offers again on manual retry
        var priorRejections = await _context.OrderDispatchRejections
            .Where(r => r.OrderId == order.Id)
            .ToListAsync(cancellationToken);
        if (priorRejections.Count > 0)
            _context.OrderDispatchRejections.RemoveRange(priorRejections);

        await _context.OrderStatusHistories.AddAsync(new OrderStatusHistory
        {
            OrderId = order.Id,
            Status = order.OrderDetail.Status,
            ActionBy = isAdmin ? OrderActionBy.Admin : OrderActionBy.RestaurantOwner,
            ChangeByUserId = actorUserId,
            ChangedAt = now,
            Note = "Bắt đầu tìm lại tài xế cho đơn hàng."
        }, cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // Immediately send an offer to the nearest eligible shipper if one is online
        await TrySendOfferToNextShipperAsync(order.Id, DateTime.UtcNow, cancellationToken);

        return Result.Success();
    }

    public Task<bool> TryOfferOrderImmediatelyAsync(
        Guid orderId,
        CancellationToken cancellationToken = default)
        => TrySendOfferToNextShipperAsync(orderId, DateTime.UtcNow, cancellationToken);

    private async Task<bool> ExpireCurrentOfferAsync(
        Guid orderId,
        string orderCode,
        Guid offeredShipperId,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var shipperUserId = await _shipperRepository.GetUserIdByShipperIdAsync(offeredShipperId, cancellationToken);

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            var detail = await _context.OrderDetails
                .FirstOrDefaultAsync(od => od.OrderId == orderId, cancellationToken);

            if (detail is null
                || detail.ShipperId.HasValue
                || detail.OfferedToShipperId != offeredShipperId
                || (detail.OfferExpiresAt.HasValue && detail.OfferExpiresAt.Value > utcNow))
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            detail.OfferedToShipperId = null;
            detail.OfferExpiresAt = null;

            await _context.OrderDispatchRejections.AddAsync(new OrderDispatchRejection
            {
                OrderId = orderId,
                ShipperId = offeredShipperId,
                Reason = $"Quá thời gian phản hồi lời mời ({_options.OfferTimeoutSeconds} giây).",
                IsTimeout = true,
                RejectedAt = utcNow
            }, cancellationToken);

            await _unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            _logger.LogWarning(ex, "Failed to expire offer for order {OrderId}", orderId);
            return false;
        }

        if (shipperUserId.HasValue)
        {
            try
            {
                await _hubContext.Clients
                    .Group(NotificationHub.GetUserGroup(shipperUserId.Value))
                    .SendAsync(OrderOfferExpiredEvent, new
                    {
                        orderId,
                        orderCode,
                        reason = "Lời mời nhận đơn đã hết thời gian phản hồi."
                    }, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to push OrderOfferExpired to shipper user {UserId}", shipperUserId.Value);
            }
        }

        return true;
    }

    private async Task<bool> TrySendOfferToNextShipperAsync(
        Guid orderId,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var detail = await _context.OrderDetails
            .AsNoTracking()
            .Include(od => od.Order)
                .ThenInclude(o => o.Restaurant)
            .Include(od => od.Order)
                .ThenInclude(o => o.Customer)
            .FirstOrDefaultAsync(od => od.OrderId == orderId, cancellationToken);

        if (detail?.Order is null
            || detail.ShipperId.HasValue
            || detail.DispatchStatus != DispatchStatus.Searching
            || (detail.OfferedToShipperId.HasValue && detail.OfferExpiresAt > utcNow))
        {
            return false;
        }

        var candidateShipperId = await _shipperAssignmentStrategy.FindShipperAsync(
            orderId,
            detail.Order.RestaurantId);

        if (!candidateShipperId.HasValue)
            return false;

        var shipper = await _context.Shippers
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == candidateShipperId.Value, cancellationToken);

        if (shipper is null)
            return false;

        var offerTimeoutSeconds = Math.Clamp(_options.OfferTimeoutSeconds, 10, 180);
        var expiresAt = utcNow.AddSeconds(offerTimeoutSeconds);

        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            var updated = await _context.OrderDetails
                .Where(od => od.OrderId == orderId
                    && od.ShipperId == null
                    && od.DispatchStatus == DispatchStatus.Searching
                    && (od.OfferedToShipperId == null || od.OfferExpiresAt == null || od.OfferExpiresAt <= utcNow))
                .ExecuteUpdateAsync(updates => updates
                    .SetProperty(od => od.OfferedToShipperId, shipper.Id)
                    .SetProperty(od => od.OfferExpiresAt, expiresAt), cancellationToken);

            if (updated == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            await transaction.CommitAsync(cancellationToken);

            var trackedDetail = _context.ChangeTracker.Entries<OrderDetail>()
                .FirstOrDefault(e => e.Entity.OrderId == orderId);
            if (trackedDetail is not null)
            {
                trackedDetail.State = EntityState.Detached;
            }
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            _logger.LogWarning(ex, "Failed to reserve offer on order {OrderId} for shipper {ShipperId}", orderId, shipper.Id);
            return false;
        }

        var offerDto = BuildOfferDto(detail, shipper, utcNow, expiresAt);

        try
        {
            await _hubContext.Clients
                .Group(NotificationHub.GetUserGroup(shipper.UserId))
                .SendAsync(OrderOfferReceivedEvent, offerDto, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to push OrderOfferReceived to shipper user {UserId}", shipper.UserId);
        }

        await SafeNotifyAsync(shipper.UserId, new NotificationRequest
        {
            Title = "Bạn có lời mời giao đơn mới",
            Message = $"Đơn #{detail.Order.OrderCode} đang chờ bạn phản hồi trong {offerTimeoutSeconds} giây.",
            Type = (int)NotificationType.DELIVERY,
            Link = "/shipper/orders"
        });

        return true;
    }

    private async Task<bool> MarkNoDriverFoundAsync(
        Guid orderId,
        string orderCode,
        Guid customerId,
        Guid restaurantId,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            var detail = await _context.OrderDetails
                .FirstOrDefaultAsync(od => od.OrderId == orderId, cancellationToken);
            if (detail is null
                || detail.DispatchStatus != DispatchStatus.Searching
                || detail.ShipperId.HasValue)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            detail.DispatchStatus = DispatchStatus.NoDriverFound;
            detail.OfferedToShipperId = null;
            detail.OfferExpiresAt = null;

            await _context.OrderStatusHistories.AddAsync(new OrderStatusHistory
            {
                OrderId = orderId,
                Status = detail.Status,
                ActionBy = OrderActionBy.System,
                ChangeByUserId = customerId,
                ChangedAt = utcNow,
                Note = "Không tìm thấy tài xế khả dụng sau thời gian chờ. Quán hoặc Admin có thể bấm tìm lại tài xế."
            }, cancellationToken);

            await _unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            _logger.LogWarning(ex, "Failed to mark NoDriverFound for order {OrderId}", orderId);
            return false;
        }

        await SafeNotifyAsync(customerId, new NotificationRequest
        {
            Title = "Chưa tìm thấy tài xế",
            Message = $"Đơn #{orderCode} hiện chưa có tài xế nhận giao. Nhà hàng và bộ phận điều phối đã được thông báo.",
            Type = (int)NotificationType.DELIVERY,
            Link = "/account?tab=orders"
        });

        var restaurantRecipients = await _restaurantRepository.GetNotificationRecipientIdsAsync(
            restaurantId, cancellationToken);
        foreach (var recipientId in restaurantRecipients)
        {
            await SafeNotifyAsync(recipientId, new NotificationRequest
            {
                Title = "Chưa tìm thấy tài xế cho đơn hàng",
                Message = $"Đơn #{orderCode} đã quá thời gian tìm tài xế. Bạn có thể bấm 'Tìm lại tài xế'.",
                Type = (int)NotificationType.DELIVERY,
                Link = "/restaurant/orders"
            });
        }

        var admins = await _userRepository.GetUsersByRoleAsync("admin");
        foreach (var admin in admins)
        {
            await SafeNotifyAsync(admin.Id, new NotificationRequest
            {
                Title = "Cảnh báo điều phối tài xế",
                Message = $"Đơn #{orderCode} chuyển sang trạng thái Không tìm thấy tài xế.",
                Type = (int)NotificationType.DELIVERY,
                Link = "/admin/orders"
            });
        }

        return true;
    }

    private static ShipperOrderOfferDto BuildOfferDto(
        OrderDetail detail,
        Shipper shipper,
        DateTime utcNow,
        DateTime expiresAt)
    {
        double? distanceKm = null;
        if (detail.Order?.Restaurant is not null
            && shipper.CurrentLatitude.HasValue
            && shipper.CurrentLongitude.HasValue
            && (shipper.CurrentLatitude.Value != 0 || shipper.CurrentLongitude.Value != 0)
            && (detail.Order.Restaurant.Latitude != 0 || detail.Order.Restaurant.Longitude != 0))
        {
            distanceKm = Math.Round(
                CalculateHaversineKm(
                    shipper.CurrentLatitude.Value,
                    shipper.CurrentLongitude.Value,
                    detail.Order.Restaurant.Latitude,
                    detail.Order.Restaurant.Longitude),
                2);
        }

        var remaining = Math.Max(0, (int)Math.Ceiling((expiresAt - utcNow).TotalSeconds));

        return new ShipperOrderOfferDto
        {
            OrderId = detail.OrderId,
            OrderCode = detail.Order?.OrderCode ?? string.Empty,
            RestaurantName = detail.Order?.Restaurant?.Name ?? string.Empty,
            RestaurantAddress = detail.Order?.Restaurant?.Address ?? string.Empty,
            CustomerName = detail.Order?.Customer?.FullName ?? detail.Order?.ReceiverName ?? "Khách hàng",
            ShippingAddress = detail.Order?.ShippingAddress ?? string.Empty,
            Subtotal = detail.Order?.Subtotal ?? 0m,
            ShippingFee = detail.Order?.ShippingFee ?? 0m,
            TotalAmount = detail.Order?.TotalAmount ?? 0m,
            PrepMinutes = detail.PrepMinutes,
            DistanceToRestaurantKm = distanceKm,
            OfferedAt = utcNow,
            ExpiresAt = expiresAt,
            RemainingSeconds = remaining
        };
    }

    private static double CalculateHaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        const double earthRadiusKm = 6371.0;
        var dLat = (lat2 - lat1) * (Math.PI / 180.0);
        var dLon = (lon2 - lon1) * (Math.PI / 180.0);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
            + Math.Cos(lat1 * (Math.PI / 180.0)) * Math.Cos(lat2 * (Math.PI / 180.0))
            * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return earthRadiusKm * c;
    }

    private async Task SafeNotifyAsync(Guid userId, NotificationRequest request)
    {
        try
        {
            await _notificationService.CreateNotificationAsync(userId, request);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send automation notification to user {UserId}", userId);
        }
    }
}
