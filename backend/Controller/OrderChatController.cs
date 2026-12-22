using System.Security.Claims;
using FoodDelivery.DTOs.Chat;
using FoodDelivery.Extensions;
using FoodDelivery.Service.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PermissionConstants = FoodDelivery.Constants.Permissions;

namespace FoodDelivery.Controllers;

[ApiController]
[Authorize]
[Route("api/orders/{orderId:guid}/chat")]
public class OrderChatController : ControllerBase
{
    private readonly IOrderChatService _orderChatService;

    public OrderChatController(IOrderChatService orderChatService)
    {
        _orderChatService = orderChatService;
    }

    [HttpGet("channels")]
    [HasPermission(PermissionConstants.Chat.View)]
    public async Task<IActionResult> GetChannels(Guid orderId, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        var roles = User.FindAll(ClaimTypes.Role).Select(r => r.Value).ToList();
        var result = await _orderChatService.GetAvailableChannelsAsync(userId, roles, orderId, cancellationToken);
        return result.ToActionResult();
    }

    [HttpGet("{channel:int}")]
    [HasPermission(PermissionConstants.Chat.View)]
    public async Task<IActionResult> GetChatRoom(Guid orderId, int channel, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(typeof(OrderChatChannel), channel))
            return BadRequest(new { isSuccess = false, errorCode = "INVALID_CHANNEL", message = "Kênh chat không hợp lệ." });

        var userId = User.GetUserId();
        var roles = User.FindAll(ClaimTypes.Role).Select(r => r.Value).ToList();
        var result = await _orderChatService.GetChatRoomAsync(
            userId,
            roles,
            orderId,
            (OrderChatChannel)channel,
            cancellationToken);
        return result.ToActionResult();
    }

    [HttpPost("{channel:int}/messages")]
    [HasPermission(PermissionConstants.Chat.Send)]
    public async Task<IActionResult> SendMessage(
        Guid orderId,
        int channel,
        [FromBody] SendOrderChatMessageDto request,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(typeof(OrderChatChannel), channel))
            return BadRequest(new { isSuccess = false, errorCode = "INVALID_CHANNEL", message = "Kênh chat không hợp lệ." });

        var userId = User.GetUserId();
        var roles = User.FindAll(ClaimTypes.Role).Select(r => r.Value).ToList();
        var result = await _orderChatService.SendMessageAsync(
            userId,
            roles,
            orderId,
            (OrderChatChannel)channel,
            request,
            cancellationToken);
        return result.ToActionResult();
    }
}
