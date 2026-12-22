using FoodDelivery.DTOs.Notification;
using FoodDelivery.Extensions;
using FoodDelivery.Service.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PermissionConstants = FoodDelivery.Constants.Permissions;

namespace FoodDelivery.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class NotificationController : ControllerBase
{
    private readonly INotificationService _notificationService;

    public NotificationController(INotificationService notificationService)
    {
        _notificationService = notificationService;
    }

    [HttpGet("")]
    [HasPermission(PermissionConstants.Notifications.View)]
    public async Task<IActionResult> GetNotifications([FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20)
    {
        var userId = User.GetUserId();
        var result = await _notificationService.GetUserNotificationsAsync(userId, pageNumber, pageSize);
        return result.ToActionResult();
    }

    [HttpGet("unread")]
    [HasPermission(PermissionConstants.Notifications.View)]
    public async Task<IActionResult> GetUnreadNotifications()
    {
        var userId = User.GetUserId();
        var result = await _notificationService.GetUnreadNotificationsAsync(userId);
        return result.ToActionResult();
    }

    [HttpGet("unread-count")]
    [HasPermission(PermissionConstants.Notifications.View)]
    public async Task<IActionResult> GetUnreadCount()
    {
        var userId = User.GetUserId();
        var result = await _notificationService.GetUnreadCountAsync(userId);
        return result.ToActionResult();
    }

    [HttpGet("{notificationId}")]
    [HasPermission(PermissionConstants.Notifications.View)]
    public async Task<IActionResult> GetNotificationById([FromRoute] Guid notificationId)
    {
        var userId = User.GetUserId();
        var result = await _notificationService.GetNotificationByIdAsync(userId, notificationId);
        return result.ToActionResult();
    }

    [HttpPost("")]
    [HasPermission(PermissionConstants.Notifications.Send)]
    public async Task<IActionResult> CreateNotification([FromBody] NotificationRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || string.IsNullOrWhiteSpace(request.Message))
            return BadRequest(new { message = "Title and Message are required" });

        // Nếu không có userId trong request, lấy từ token (gửi cho chính mình)
        var userId = User.GetUserId();
        var result = await _notificationService.CreateNotificationAsync(userId, request);

        if (!result.IsSuccess)
            return BadRequest(result);

        return CreatedAtAction(nameof(GetNotificationById), new { notificationId = result.Data?.Id }, result);
    }

    [HttpPut("{notificationId}/read")]
    [HasPermission(PermissionConstants.Notifications.MarkAsRead)]
    public async Task<IActionResult> MarkAsRead([FromRoute] Guid notificationId)
    {
        var userId = User.GetUserId();
        var result = await _notificationService.MarkAsReadAsync(userId, notificationId);
        return result.ToActionResult();
    }

    [HttpPut("mark-all-read")]
    [HasPermission(PermissionConstants.Notifications.MarkAsRead)]
    public async Task<IActionResult> MarkAllAsRead()
    {
        var userId = User.GetUserId();
        var result = await _notificationService.MarkAllAsReadAsync(userId);
        return result.ToActionResult();
    }


    [HttpDelete("{notificationId}")]
    [HasPermission(PermissionConstants.Notifications.Delete)]
    public async Task<IActionResult> DeleteNotification([FromRoute] Guid notificationId)
    {
        var userId = User.GetUserId();
        var result = await _notificationService.DeleteNotificationAsync(userId, notificationId);
        return result.ToActionResult();
    }
}
