using FoodDelivery.Common;
using FoodDelivery.DTOs.Chat;
using FoodDelivery.Entities;
using FoodDelivery.Service.Interfaces;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FoodDelivery.Service.Implements;

public sealed class OrderChatService : IOrderChatService
{
    public const string ReceiveOrderChatMessageEvent = "ReceiveOrderChatMessage";
    public const string OrderChatStateChangedEventName = "OrderChatStateChanged";
    public const string OrderChatIncomingAlertEventName = "OrderChatIncomingAlert";

    private const int MaxMessageLength = 1000;
    private const int MaxMessagesPerRoom = 200;

    private readonly FoodContext _context;
    private readonly IHubContext<NotificationHub> _hubContext;
    private readonly ILogger<OrderChatService> _logger;

    public OrderChatService(
        FoodContext context,
        IHubContext<NotificationHub> hubContext,
        ILogger<OrderChatService> logger)
    {
        _context = context;
        _hubContext = hubContext;
        _logger = logger;
    }

    public async Task<Result<List<OrderChatChannelSummaryDto>>> GetAvailableChannelsAsync(
        Guid userId,
        List<string> roles,
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        var order = await LoadOrderForChatAsync(orderId, cancellationToken);
        if (order?.OrderDetail is null)
            return HttpErrors.NotFound<List<OrderChatChannelSummaryDto>>("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng.");

        var access = ResolveAccess(order, userId, roles);
        var accessibleChannels = new List<OrderChatChannel>();
        if (access.CanAccessRestaurantChannel)
            accessibleChannels.Add(OrderChatChannel.CustomerRestaurant);
        if (access.CanAccessShipperChannel)
            accessibleChannels.Add(OrderChatChannel.CustomerShipper);

        if (accessibleChannels.Count == 0)
            return HttpErrors.Forbidden<List<OrderChatChannelSummaryDto>>(
                "CHAT_FORBIDDEN",
                "Bạn không có quyền xem trò chuyện của đơn hàng này.");

        var channelStats = await _context.OrderChatMessages
            .AsNoTracking()
            .Where(m => m.OrderId == orderId && accessibleChannels.Contains(m.Channel))
            .OrderByDescending(m => m.SentAt)
            .ToListAsync(cancellationToken);

        var isLocked = IsOrderLocked(order.OrderDetail.Status);
        var lockReason = GetLockReason(order.OrderDetail.Status);

        var summaries = new List<OrderChatChannelSummaryDto>();
        foreach (var channel in accessibleChannels)
        {
            var channelMessages = channelStats.Where(m => m.Channel == channel).ToList();
            var last = channelMessages.FirstOrDefault();
            var (canSend, statusMessage) = EvaluateSendPermission(order, access, channel, isLocked, lockReason);
            var (counterpartName, counterpartPhone, _) = ResolveCounterpartInfo(order, access, channel);

            summaries.Add(new OrderChatChannelSummaryDto
            {
                Channel = channel,
                Title = channel == OrderChatChannel.CustomerRestaurant
                    ? (access.IsRestaurantSide && !access.IsCustomer ? "Khách hàng" : "Nhà hàng")
                    : (access.IsAssignedShipper && !access.IsCustomer ? "Khách hàng" : "Tài xế giao hàng"),
                CounterpartName = counterpartName,
                CounterpartPhone = counterpartPhone,
                IsAvailable = channel == OrderChatChannel.CustomerRestaurant || order.OrderDetail.ShipperId.HasValue,
                IsLocked = isLocked,
                CanSend = canSend,
                StatusMessage = statusMessage,
                MessageCount = channelMessages.Count,
                LastMessagePreview = last is null ? null : TruncatePreview(last.Content),
                LastMessageAt = last?.SentAt
            });
        }

        return Result<List<OrderChatChannelSummaryDto>>.Success(summaries);
    }

    public async Task<Result<OrderChatRoomDto>> GetChatRoomAsync(
        Guid userId,
        List<string> roles,
        Guid orderId,
        OrderChatChannel channel,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(typeof(OrderChatChannel), channel))
            return HttpErrors.BadRequest<OrderChatRoomDto>("INVALID_CHANNEL", "Kênh chat không hợp lệ.");

        var order = await LoadOrderForChatAsync(orderId, cancellationToken);
        if (order?.OrderDetail is null)
            return HttpErrors.NotFound<OrderChatRoomDto>("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng.");

        var access = ResolveAccess(order, userId, roles);
        if (!CanAccessChannel(access, channel))
            return HttpErrors.Forbidden<OrderChatRoomDto>(
                "CHAT_FORBIDDEN",
                "Bạn không có quyền truy cập phòng chat này.");

        var isLocked = IsOrderLocked(order.OrderDetail.Status);
        var lockReason = GetLockReason(order.OrderDetail.Status);
        var (canSend, cannotSendReason) = EvaluateSendPermission(order, access, channel, isLocked, lockReason);
        var (counterpartName, counterpartPhone, counterpartRoleLabel) = ResolveCounterpartInfo(order, access, channel);

        var messages = await _context.OrderChatMessages
            .AsNoTracking()
            .Where(m => m.OrderId == orderId && m.Channel == channel)
            .OrderByDescending(m => m.SentAt)
            .Take(MaxMessagesPerRoom)
            .ToListAsync(cancellationToken);

        messages.Reverse();

        var shipper = order.OrderDetail.Shipper;
        var vehicleInfo = shipper is null
            ? null
            : string.Join(" · ", new[] { shipper.VehicleType, shipper.VehiclePlate }.Where(s => !string.IsNullOrWhiteSpace(s)));

        return Result<OrderChatRoomDto>.Success(new OrderChatRoomDto
        {
            OrderId = order.Id,
            OrderCode = order.OrderCode,
            Channel = channel,
            OrderStatus = order.OrderDetail.Status,
            IsLocked = isLocked,
            LockReason = lockReason,
            CanSend = canSend,
            CannotSendReason = cannotSendReason,
            CounterpartName = counterpartName,
            CounterpartPhone = counterpartPhone,
            CounterpartRoleLabel = counterpartRoleLabel,
            IsCounterpartAssigned = channel == OrderChatChannel.CustomerRestaurant || shipper is not null,
            ShipperVehicleInfo = string.IsNullOrWhiteSpace(vehicleInfo) ? null : vehicleInfo,
            Messages = messages.Select(MapToDto).ToList()
        });
    }

    public async Task<Result<OrderChatMessageDto>> SendMessageAsync(
        Guid userId,
        List<string> roles,
        Guid orderId,
        OrderChatChannel channel,
        SendOrderChatMessageDto request,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(typeof(OrderChatChannel), channel))
            return HttpErrors.BadRequest<OrderChatMessageDto>("INVALID_CHANNEL", "Kênh chat không hợp lệ.");

        var content = request.Content?.Trim() ?? string.Empty;
        if (content.Length == 0 || content.Length > MaxMessageLength)
            return HttpErrors.BadRequest<OrderChatMessageDto>(
                "INVALID_MESSAGE",
                $"Nội dung tin nhắn phải từ 1 đến {MaxMessageLength} ký tự.");

        var order = await LoadOrderForChatAsync(orderId, cancellationToken);
        if (order?.OrderDetail is null)
            return HttpErrors.NotFound<OrderChatMessageDto>("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng.");

        var access = ResolveAccess(order, userId, roles);
        if (!CanAccessChannel(access, channel))
            return HttpErrors.Forbidden<OrderChatMessageDto>(
                "CHAT_FORBIDDEN",
                "Bạn không có quyền nhắn tin trong phòng chat này.");

        var isLocked = IsOrderLocked(order.OrderDetail.Status);
        var lockReason = GetLockReason(order.OrderDetail.Status);
        if (isLocked)
            return HttpErrors.BadRequest<OrderChatMessageDto>("CHAT_LOCKED", lockReason!);

        if (channel == OrderChatChannel.CustomerShipper && order.OrderDetail.ShipperId is null)
            return HttpErrors.BadRequest<OrderChatMessageDto>(
                "SHIPPER_NOT_ASSIGNED",
                "Đơn hàng chưa có tài xế nhận giao nên chưa thể nhắn tin với tài xế.");

        var (senderRole, senderDisplayName) = ResolveSenderIdentity(order, access, channel, userId, request.SenderContext);
        if (senderRole == OrderActionBy.Admin)
            return HttpErrors.Forbidden<OrderChatMessageDto>(
                "CHAT_READ_ONLY",
                "Quản trị viên chỉ có quyền xem lịch sử trò chuyện.");

        var message = new OrderChatMessage
        {
            Id = Guid.NewGuid(),
            OrderId = order.Id,
            Channel = channel,
            SenderUserId = userId,
            SenderDisplayName = senderDisplayName,
            SenderRole = senderRole,
            Content = content,
            IsSystemMessage = false,
            SentAt = DateTime.UtcNow
        };

        await _context.OrderChatMessages.AddAsync(message, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);

        var dto = MapToDto(message);
        await BroadcastMessageAsync(order, dto, userId, cancellationToken);

        return Result<OrderChatMessageDto>.Success(dto);
    }

    public async Task PostSystemMessageAsync(
        Guid orderId,
        OrderChatChannel channel,
        Guid actorUserId,
        string content,
        CancellationToken cancellationToken = default)
    {
        var trimmed = content?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
            return;

        if (trimmed.Length > MaxMessageLength)
            trimmed = trimmed[..MaxMessageLength];

        try
        {
            var message = new OrderChatMessage
            {
                Id = Guid.NewGuid(),
                OrderId = orderId,
                Channel = channel,
                SenderUserId = actorUserId,
                SenderDisplayName = "Hệ thống",
                SenderRole = OrderActionBy.System,
                Content = trimmed,
                IsSystemMessage = true,
                SentAt = DateTime.UtcNow
            };

            await _context.OrderChatMessages.AddAsync(message, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);

            await _hubContext.Clients
                .Group(NotificationHub.GetOrderChatGroup(orderId, channel))
                .SendAsync(ReceiveOrderChatMessageEvent, MapToDto(message), cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to post system chat message for order {OrderId} channel {Channel}", orderId, channel);
        }
    }

    public async Task NotifyOrderStateChangedAsync(
        Guid orderId,
        OrderStatus newStatus,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var order = await _context.Orders
                .AsNoTracking()
                .Include(o => o.OrderDetail)
                    .ThenInclude(od => od.Shipper)
                        .ThenInclude(s => s!.User)
                .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

            if (order?.OrderDetail is null)
                return;

            var isLocked = IsOrderLocked(newStatus);
            var payload = new OrderChatStateChangedEvent
            {
                OrderId = order.Id,
                OrderCode = order.OrderCode,
                OrderStatus = newStatus,
                IsLocked = isLocked,
                LockReason = GetLockReason(newStatus),
                HasShipper = order.OrderDetail.ShipperId.HasValue,
                ShipperName = order.OrderDetail.Shipper?.User?.FullName
            };

            await _hubContext.Clients
                .Group(NotificationHub.GetOrderChatGroup(order.Id, OrderChatChannel.CustomerRestaurant))
                .SendAsync(OrderChatStateChangedEventName, payload, cancellationToken);

            await _hubContext.Clients
                .Group(NotificationHub.GetOrderChatGroup(order.Id, OrderChatChannel.CustomerShipper))
                .SendAsync(OrderChatStateChangedEventName, payload, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to push OrderChatStateChanged for order {OrderId}", orderId);
        }
    }

    private async Task<Order?> LoadOrderForChatAsync(Guid orderId, CancellationToken cancellationToken)
    {
        return await _context.Orders
            .AsNoTracking()
            .Include(o => o.Customer)
            .Include(o => o.Restaurant)
                .ThenInclude(r => r.Staff)
                    .ThenInclude(s => s.User)
            .Include(o => o.OrderDetail)
                .ThenInclude(od => od.Shipper)
                    .ThenInclude(s => s!.User)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
    }

    private async Task BroadcastMessageAsync(
        Order order,
        OrderChatMessageDto dto,
        Guid senderUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            await _hubContext.Clients
                .Group(NotificationHub.GetOrderChatGroup(order.Id, dto.Channel))
                .SendAsync(ReceiveOrderChatMessageEvent, dto, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to broadcast chat message {MessageId} to order group {OrderId}", dto.Id, order.Id);
        }

        var recipientIds = ResolveAlertRecipients(order, dto.Channel, dto.SenderRole, senderUserId);
        if (recipientIds.Count == 0)
            return;

        await UpsertChatNotificationsAsync(order, dto, recipientIds, cancellationToken);

        var alert = new OrderChatIncomingAlertEvent
        {
            OrderId = order.Id,
            OrderCode = order.OrderCode,
            Channel = dto.Channel,
            MessageId = dto.Id,
            SenderDisplayName = dto.SenderDisplayName,
            SenderRole = dto.SenderRole,
            Preview = TruncatePreview(dto.Content),
            SentAt = dto.SentAt
        };

        foreach (var recipientId in recipientIds)
        {
            try
            {
                await _hubContext.Clients
                    .Group(NotificationHub.GetUserGroup(recipientId))
                    .SendAsync(OrderChatIncomingAlertEventName, alert, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to push chat alert to user {UserId}", recipientId);
            }
        }
    }

    private async Task UpsertChatNotificationsAsync(
        Order order,
        OrderChatMessageDto dto,
        List<Guid> recipientIds,
        CancellationToken cancellationToken)
    {
        try
        {
            var channelCode = (int)dto.Channel;
            var channelMarker = $"chatChannel={channelCode}";
            var title = $"Tin nhắn mới · #{order.OrderCode}";
            var message = $"{dto.SenderDisplayName}: {TruncatePreview(dto.Content)}";
            var type = dto.Channel == OrderChatChannel.CustomerShipper
                ? NotificationType.DELIVERY
                : NotificationType.ORDER;

            var existingUnread = await _context.Notifications
                .Where(n => recipientIds.Contains(n.UserId)
                    && !n.IsRead
                    && n.RelatedOrderId == order.Id
                    && n.Link != null
                    && n.Link.Contains(channelMarker))
                .ToListAsync(cancellationToken);

            foreach (var recipientId in recipientIds)
            {
                var link = BuildChatNotificationLink(order, dto.Channel, dto.SenderRole);
                var existing = existingUnread.FirstOrDefault(n => n.UserId == recipientId);
                if (existing is not null)
                {
                    existing.Title = title;
                    existing.Message = message;
                    existing.Link = link;
                    existing.CreatedAt = dto.SentAt;
                }
                else
                {
                    await _context.Notifications.AddAsync(new Notification
                    {
                        Id = Guid.NewGuid(),
                        UserId = recipientId,
                        Title = title,
                        Message = message,
                        Type = type,
                        IsRead = false,
                        CreatedAt = dto.SentAt,
                        Link = link,
                        RelatedOrderId = order.Id
                    }, cancellationToken);
                }
            }

            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to persist chat notification for order {OrderId}", order.Id);
        }
    }

    private static string BuildChatNotificationLink(
        Order order,
        OrderChatChannel channel,
        OrderActionBy senderRole)
    {
        var encodedCode = Uri.EscapeDataString(order.OrderCode);
        var query = $"chatOrderId={order.Id}&chatCode={encodedCode}&chatChannel={(int)channel}";

        if (senderRole == OrderActionBy.Customer)
        {
            return channel == OrderChatChannel.CustomerShipper
                ? $"/shipper/assigned?{query}&chatContext=Shipper"
                : $"/restaurant/orders?{query}&chatContext=Restaurant";
        }

        return $"/account?tab=orders&{query}&chatContext=Customer";
    }

    private static List<Guid> ResolveAlertRecipients(
        Order order,
        OrderChatChannel channel,
        OrderActionBy senderRole,
        Guid senderUserId)
    {
        var recipients = new HashSet<Guid>();

        if (channel == OrderChatChannel.CustomerRestaurant)
        {
            if (senderRole == OrderActionBy.Customer)
            {
                recipients.Add(order.Restaurant.OwnerId);
                foreach (var staff in order.Restaurant.Staff.Where(s => s.IsActive))
                    recipients.Add(staff.UserId);
            }
            else
            {
                recipients.Add(order.CustomerId);
            }
        }
        else if (channel == OrderChatChannel.CustomerShipper)
        {
            if (senderRole == OrderActionBy.Customer)
            {
                if (order.OrderDetail.Shipper is not null)
                    recipients.Add(order.OrderDetail.Shipper.UserId);
            }
            else
            {
                recipients.Add(order.CustomerId);
            }
        }

        recipients.Remove(senderUserId);
        return recipients.ToList();
    }

    private static ParticipantAccess ResolveAccess(Order order, Guid userId, List<string> roles)
    {
        var isCustomer = order.CustomerId == userId;
        var isRestaurantOwner = order.Restaurant.OwnerId == userId;
        var isRestaurantStaff = order.Restaurant.Staff.Any(s => s.UserId == userId && s.IsActive);
        var isAssignedShipper = order.OrderDetail.Shipper is not null && order.OrderDetail.Shipper.UserId == userId;
        var isAdmin = roles.Any(r => r.Equals("Admin", StringComparison.OrdinalIgnoreCase));

        return new ParticipantAccess(
            isCustomer,
            isRestaurantOwner,
            isRestaurantStaff,
            isAssignedShipper,
            isAdmin);
    }

    private static bool CanAccessChannel(ParticipantAccess access, OrderChatChannel channel) =>
        channel switch
        {
            OrderChatChannel.CustomerRestaurant => access.CanAccessRestaurantChannel,
            OrderChatChannel.CustomerShipper => access.CanAccessShipperChannel,
            _ => false
        };

    private static (bool CanSend, string? Reason) EvaluateSendPermission(
        Order order,
        ParticipantAccess access,
        OrderChatChannel channel,
        bool isLocked,
        string? lockReason)
    {
        if (isLocked)
            return (false, lockReason);

        if (channel == OrderChatChannel.CustomerShipper && order.OrderDetail.ShipperId is null)
            return (false, "Chưa có tài xế nhận đơn. Phòng chat với tài xế sẽ mở ngay khi có tài xế nhận giao.");

        var isDirectParticipant = channel == OrderChatChannel.CustomerRestaurant
            ? access.IsCustomer || access.IsRestaurantSide
            : access.IsCustomer || access.IsAssignedShipper;

        if (!isDirectParticipant)
            return (false, "Quản trị viên chỉ có quyền xem lịch sử trò chuyện.");

        return (true, null);
    }

    private static (string Name, string? Phone, string RoleLabel) ResolveCounterpartInfo(
        Order order,
        ParticipantAccess access,
        OrderChatChannel channel)
    {
        var customerName = string.IsNullOrWhiteSpace(order.ReceiverName)
            ? (order.Customer?.FullName ?? "Khách hàng")
            : order.ReceiverName;
        var customerPhone = string.IsNullOrWhiteSpace(order.ReceiverPhone)
            ? order.Customer?.Phone
            : order.ReceiverPhone;

        if (channel == OrderChatChannel.CustomerRestaurant)
        {
            if (access.IsRestaurantSide && !access.IsCustomer)
                return (customerName, customerPhone, "Khách hàng");

            return (order.Restaurant.Name, order.Restaurant.Phone, "Nhà hàng");
        }

        if (access.IsAssignedShipper && !access.IsCustomer)
            return (customerName, customerPhone, "Khách hàng");

        var shipperUser = order.OrderDetail.Shipper?.User;
        if (shipperUser is null)
            return ("Đang tìm tài xế...", null, "Tài xế giao hàng");

        return (shipperUser.FullName, shipperUser.Phone, "Tài xế giao hàng");
    }

    private static (OrderActionBy Role, string DisplayName) ResolveSenderIdentity(
        Order order,
        ParticipantAccess access,
        OrderChatChannel channel,
        Guid userId,
        string? senderContext)
    {
        var context = senderContext?.Trim();

        if (channel == OrderChatChannel.CustomerRestaurant)
        {
            if (string.Equals(context, "Restaurant", StringComparison.OrdinalIgnoreCase) && access.IsRestaurantSide)
                return ResolveRestaurantSender(order, access, userId);

            if (string.Equals(context, "Customer", StringComparison.OrdinalIgnoreCase) && access.IsCustomer)
                return (OrderActionBy.Customer, order.Customer?.FullName ?? order.ReceiverName ?? "Khách hàng");

            if (access.IsCustomer)
                return (OrderActionBy.Customer, order.Customer?.FullName ?? order.ReceiverName ?? "Khách hàng");

            if (access.IsRestaurantSide)
                return ResolveRestaurantSender(order, access, userId);
        }
        else if (channel == OrderChatChannel.CustomerShipper)
        {
            if (string.Equals(context, "Shipper", StringComparison.OrdinalIgnoreCase) && access.IsAssignedShipper)
                return (OrderActionBy.Shipper, order.OrderDetail.Shipper?.User?.FullName ?? "Tài xế");

            if (string.Equals(context, "Customer", StringComparison.OrdinalIgnoreCase) && access.IsCustomer)
                return (OrderActionBy.Customer, order.Customer?.FullName ?? order.ReceiverName ?? "Khách hàng");

            if (access.IsAssignedShipper && !access.IsCustomer)
                return (OrderActionBy.Shipper, order.OrderDetail.Shipper?.User?.FullName ?? "Tài xế");

            if (access.IsCustomer)
                return (OrderActionBy.Customer, order.Customer?.FullName ?? order.ReceiverName ?? "Khách hàng");

            if (access.IsAssignedShipper)
                return (OrderActionBy.Shipper, order.OrderDetail.Shipper?.User?.FullName ?? "Tài xế");
        }

        return (OrderActionBy.Admin, "Quản trị viên");
    }

    private static (OrderActionBy Role, string DisplayName) ResolveRestaurantSender(
        Order order,
        ParticipantAccess access,
        Guid userId)
    {
        if (access.IsRestaurantOwner)
            return (OrderActionBy.RestaurantOwner, order.Restaurant.Name);

        var staff = order.Restaurant.Staff.FirstOrDefault(s => s.UserId == userId && s.IsActive);
        var staffName = staff?.User?.FullName;
        var displayName = string.IsNullOrWhiteSpace(staffName)
            ? order.Restaurant.Name
            : $"{staffName} · {order.Restaurant.Name}";
        return (OrderActionBy.RestaurantStaff, displayName);
    }

    private static bool IsOrderLocked(OrderStatus status) =>
        status is OrderStatus.Completed or OrderStatus.Cancelled;

    private static string? GetLockReason(OrderStatus status) => status switch
    {
        OrderStatus.Completed => "Đơn hàng đã hoàn tất. Cuộc trò chuyện đã tự động khóa (chỉ xem lại lịch sử).",
        OrderStatus.Cancelled => "Đơn hàng đã bị hủy. Cuộc trò chuyện đã tự động khóa (chỉ xem lại lịch sử).",
        _ => null
    };

    private static string TruncatePreview(string content) =>
        content.Length <= 80 ? content : $"{content[..77]}...";

    private static OrderChatMessageDto MapToDto(OrderChatMessage message) => new()
    {
        Id = message.Id,
        OrderId = message.OrderId,
        Channel = message.Channel,
        SenderUserId = message.SenderUserId,
        SenderDisplayName = message.SenderDisplayName,
        SenderRole = message.SenderRole,
        Content = message.Content,
        IsSystemMessage = message.IsSystemMessage,
        SentAt = message.SentAt
    };

    private sealed record ParticipantAccess(
        bool IsCustomer,
        bool IsRestaurantOwner,
        bool IsRestaurantStaff,
        bool IsAssignedShipper,
        bool IsAdmin)
    {
        public bool IsRestaurantSide => IsRestaurantOwner || IsRestaurantStaff;
        public bool CanAccessRestaurantChannel => IsCustomer || IsRestaurantSide || IsAdmin;
        public bool CanAccessShipperChannel => IsCustomer || IsAssignedShipper || IsAdmin;
    }
}
