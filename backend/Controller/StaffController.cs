using FoodDelivery.DTOs.Staff;
using FoodDelivery.DTOs.Review;
using FoodDelivery.DTOs.Order;
using FoodDelivery.Entities;
using FoodDelivery.Extensions;
using FoodDelivery.Service.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PermissionConstants = FoodDelivery.Constants.Permissions;

namespace FoodDelivery.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class StaffController : ControllerBase
{
    private readonly IStaffService _staffService;
    private readonly FoodContext _context;

    public StaffController(IStaffService staffService, FoodContext context)
    {
        _staffService = staffService;
        _context = context;
    }

    [HasPermission(PermissionConstants.Dashboard.ViewOwn)]
    [HttpGet("stats")]
    public async Task<IActionResult> GetDashboardStats()
    {
        var userId = User.GetUserId();
        var result = await _staffService.GetDashboardStats(userId);
        
        if (!result.IsSuccess)
            return BadRequest(result);

        return Ok(result);
    }

    [HasPermission(PermissionConstants.Dashboard.ViewOwn)]
    [HttpGet("analytics")]
    public async Task<IActionResult> GetRestaurantAnalytics([FromQuery] string period = "daily")
    {
        var result = await _staffService.GetRestaurantAnalytics(User.GetUserId(), period);
        if (!result.IsSuccess)
            return BadRequest(result);
        return Ok(result);
    }

    [HasPermission(PermissionConstants.Orders.View)]
    [HttpGet("orders")]
    public async Task<IActionResult> GetOrdersForPreparation()
    {
        var userId = User.GetUserId();
        var result = await _staffService.GetOrdersForPreparation(userId);
        
        if (!result.IsSuccess)
            return BadRequest(result);

        return Ok(result);
    }

    [HasPermission(PermissionConstants.Orders.ViewHistory)]
    [HttpGet("completed-orders")]
    public async Task<IActionResult> GetCompletedOrders([FromQuery] int days = 30)
    {
        var userId = User.GetUserId();
        var result = await _staffService.GetCompletedOrders(userId, days);
        
        if (!result.IsSuccess)
            return BadRequest(result);

        return Ok(result);
    }

    [HasPermission(PermissionConstants.Review.View)]
    [HttpGet("reviews")]
    public async Task<IActionResult> GetReviews([FromQuery] int? rating = null)
    {
        var userId = User.GetUserId();
        var result = await _staffService.GetRestaurantReviews(userId, rating);
        
        if (!result.IsSuccess)
            return BadRequest(result);

        return Ok(result);
    }

    [HasPermission(PermissionConstants.Orders.View)]
    [HttpGet("orders/{orderId}")]
    public async Task<IActionResult> GetOrderDetails([FromRoute] Guid orderId)
    {
        var userId = User.GetUserId();
        var result = await _staffService.GetOrderDetails(userId, orderId);
        
        if (!result.IsSuccess)
            return BadRequest(result);

        return Ok(result);
    }

    [HasPermission(PermissionConstants.Orders.UpdateStatus)]
    [HttpPut("orders/{orderId}/status")]
    public async Task<IActionResult> UpdateOrderStatus([FromRoute] Guid orderId, [FromBody] UpdateOrderStatusRequest request)
    {
        var userId = User.GetUserId();
        var result = await _staffService.UpdateOrderStatus(userId, orderId, request.Status);
        
        if (!result.IsSuccess)
            return BadRequest(result);

        return Ok(result);
    }

    [HasPermission(PermissionConstants.Accounts.ViewOwn)]
    [HttpGet("profile")]
    public async Task<IActionResult> GetProfile()
    {
        var userId = User.GetUserId();
        var result = await _staffService.GetStaffProfile(userId);
        
        if (!result.IsSuccess)
            return BadRequest(result);

        return Ok(result);
    }

    // Helper endpoint to initialize staff for current user (for testing/setup)
    [HasPermission(PermissionConstants.Staffs.Create)]
    [HttpPost("initialize")]
    public async Task<IActionResult> InitializeStaffProfile()
    {
        var userId = User.GetUserId();
        // Get first restaurant (for testing)
        var restaurant = await _context.Restaurants.FirstOrDefaultAsync();
        if (restaurant == null)
            return BadRequest(new { message = "No restaurant found" });

        // Check if staff already exists
        var existingStaff = await _context.Staff.FirstOrDefaultAsync(s => s.UserId == userId);
        if (existingStaff != null)
            return Ok(new { message = "Staff profile already exists", data = existingStaff });

        // Create new staff record
        var staff = new Staff
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            RestaurantId = restaurant.Id,
            Position = "Cook",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        _context.Staff.Add(staff);
        await _context.SaveChangesAsync();

        return Ok(new { message = "Staff profile created successfully", data = staff });
    }

    [HasPermission(PermissionConstants.Orders.Confirm)]
    [HttpPost("orders/{orderId}/confirm")]
    public async Task<IActionResult> ConfirmOrder([FromRoute] Guid orderId, [FromQuery] int? prepMinutes = null)
    {
        var userId = User.GetUserId();
        var result = await _staffService.ConfirmOrder(userId, orderId, prepMinutes);
        
        if (!result.IsSuccess)
            return BadRequest(result);

        return Ok(result);
    }

    [HasPermission(PermissionConstants.Orders.StartPreparing)]
    [HttpPost("orders/{orderId}/start-preparing")]
    public async Task<IActionResult> StartPreparingOrder([FromRoute] Guid orderId)
    {
        var userId = User.GetUserId();
        var result = await _staffService.StartPreparingOrder(userId, orderId);
        
        if (!result.IsSuccess)
            return BadRequest(result);

        return Ok(result);
    }

    [HasPermission(PermissionConstants.Orders.MarkAsReady)]
    [HttpPost("orders/{orderId}/mark-ready")]
    public async Task<IActionResult> MarkOrderReady([FromRoute] Guid orderId)
    {
        var userId = User.GetUserId();
        var result = await _staffService.MarkOrderReady(userId, orderId);
        
        if (!result.IsSuccess)
            return BadRequest(result);

        return Ok(result);
    }

    [HasPermission(PermissionConstants.Orders.UpdateStatus)]
    [HttpPost("orders/{orderId}/report-issue")]
    public async Task<IActionResult> ReportOrderIssue([FromRoute] Guid orderId, [FromBody] ReportIssueRequest request)
    {
        var userId = User.GetUserId();
        var result = await _staffService.ReportOrderIssue(userId, orderId, request.IssueDescription, request.IssueType);
        
        if (!result.IsSuccess)
            return BadRequest(result);

        return Ok(result);
    }

    [HasPermission(PermissionConstants.Orders.OutOfStock)]
    [HttpPost("orders/{orderId}/report-out-of-stock")]
    public async Task<IActionResult> ReportOutOfStock(
        [FromRoute] Guid orderId,
        [FromBody] ReportOutOfStockRequest request)
    {
        var result = await _staffService.ReportOutOfStock(
            User.GetUserId(),
            orderId,
            request.RemovedProductIds,
            request.Note);

        if (!result.IsSuccess)
            return BadRequest(result);

        return Ok(result);
    }

    [HasPermission(PermissionConstants.Orders.Cancel)]
    [HttpPost("orders/{orderId}/cancel")]
    public async Task<IActionResult> CancelOrder(
        [FromRoute] Guid orderId,
        [FromBody] CancelOrderRequestDto request)
    {
        var userId = User.GetUserId();
        var result = await _staffService.CancelOrder(userId, orderId, request.Reason);
        if (!result.IsSuccess)
            return BadRequest(result);

        return Ok(result);
    }
}
