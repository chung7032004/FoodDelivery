using FoodDelivery.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

[Authorize]
public class NotificationHub : Hub
{
    private readonly FoodContext _context;

    public NotificationHub(FoodContext context)
    {
        _context = context;
    }

    public static string GetUserGroup(Guid userId) => $"user:{userId}";
    public static string GetOrderTrackingGroup(Guid orderId) => $"order:{orderId}";
    public static string GetOrderChatGroup(Guid orderId, OrderChatChannel channel) => $"order:{orderId}:chat:{(int)channel}";

    public override async Task OnConnectedAsync()
    {
        if (Context.User == null || !Context.User.TryGetUserId(out var userId))
        {
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GetUserGroup(userId));
        await base.OnConnectedAsync();
    }

    public async Task<bool> JoinOrderTracking(Guid orderId)
    {
        if (Context.User == null || !Context.User.TryGetUserId(out var userId))
            return false;

        var isAdmin = Context.User.IsInRole("Admin");
        if (!isAdmin)
        {
            var canTrack = await _context.Orders
                .AsNoTracking()
                .AnyAsync(o => o.Id == orderId
                    && (o.CustomerId == userId
                        || o.Restaurant.OwnerId == userId
                        || o.Restaurant.Staff.Any(s => s.UserId == userId && s.IsActive)
                        || (o.OrderDetail != null
                            && o.OrderDetail.Shipper != null
                            && o.OrderDetail.Shipper.UserId == userId)));
            if (!canTrack)
                return false;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GetOrderTrackingGroup(orderId));
        return true;
    }

    public async Task LeaveOrderTracking(Guid orderId)
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, GetOrderTrackingGroup(orderId));
    }

    public async Task<bool> JoinOrderChat(Guid orderId, int channel)
    {
        if (!Enum.IsDefined(typeof(OrderChatChannel), channel))
            return false;

        if (Context.User == null || !Context.User.TryGetUserId(out var userId))
            return false;

        var parsedChannel = (OrderChatChannel)channel;
        var isAdmin = Context.User.IsInRole("Admin");
        if (!isAdmin)
        {
            var canJoin = parsedChannel switch
            {
                OrderChatChannel.CustomerRestaurant => await _context.Orders
                    .AsNoTracking()
                    .AnyAsync(o => o.Id == orderId
                        && (o.CustomerId == userId
                            || o.Restaurant.OwnerId == userId
                            || o.Restaurant.Staff.Any(s => s.UserId == userId && s.IsActive))),
                OrderChatChannel.CustomerShipper => await _context.Orders
                    .AsNoTracking()
                    .AnyAsync(o => o.Id == orderId
                        && (o.CustomerId == userId
                            || (o.OrderDetail != null
                                && o.OrderDetail.Shipper != null
                                && o.OrderDetail.Shipper.UserId == userId))),
                _ => false
            };

            if (!canJoin)
                return false;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GetOrderChatGroup(orderId, parsedChannel));
        return true;
    }

    public async Task LeaveOrderChat(Guid orderId, int channel)
    {
        if (!Enum.IsDefined(typeof(OrderChatChannel), channel))
            return;

        await Groups.RemoveFromGroupAsync(
            Context.ConnectionId,
            GetOrderChatGroup(orderId, (OrderChatChannel)channel));
    }
}
