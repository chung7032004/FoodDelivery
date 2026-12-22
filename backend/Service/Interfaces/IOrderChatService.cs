using FoodDelivery.Common;
using FoodDelivery.DTOs.Chat;

namespace FoodDelivery.Service.Interfaces;

public interface IOrderChatService
{
    Task<Result<List<OrderChatChannelSummaryDto>>> GetAvailableChannelsAsync(
        Guid userId,
        List<string> roles,
        Guid orderId,
        CancellationToken cancellationToken = default);

    Task<Result<OrderChatRoomDto>> GetChatRoomAsync(
        Guid userId,
        List<string> roles,
        Guid orderId,
        OrderChatChannel channel,
        CancellationToken cancellationToken = default);

    Task<Result<OrderChatMessageDto>> SendMessageAsync(
        Guid userId,
        List<string> roles,
        Guid orderId,
        OrderChatChannel channel,
        SendOrderChatMessageDto request,
        CancellationToken cancellationToken = default);

    Task PostSystemMessageAsync(
        Guid orderId,
        OrderChatChannel channel,
        Guid actorUserId,
        string content,
        CancellationToken cancellationToken = default);

    Task NotifyOrderStateChangedAsync(
        Guid orderId,
        OrderStatus newStatus,
        CancellationToken cancellationToken = default);
}
