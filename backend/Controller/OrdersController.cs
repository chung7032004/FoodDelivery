using System.Security.Claims;
using FoodDelivery.DTOs.Order;
using FoodDelivery.Extensions;
using FoodDelivery.Service.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using PermissionConstants = FoodDelivery.Constants.Permissions;
namespace FoodDelivery.Controllers;

[ApiController]
[Route("api/")]
public class OrdersController : ControllerBase
{
    private readonly IOrderService _orderService;
    private readonly IOrderTrackingService _trackingService;
    private readonly IOrderAutomationService _automationService;
    private readonly IIdempotencyService? _idempotencyService;
    private readonly ILogger<OrdersController> _logger;
    public OrdersController(
        IOrderService orderService,
        IOrderTrackingService trackingService,
        IOrderAutomationService automationService,
        IIdempotencyService? idempotencyService = null,
        ILogger<OrdersController>? logger = null)
    {
        _orderService = orderService;
        _trackingService = trackingService;
        _automationService = automationService;
        _idempotencyService = idempotencyService;
        _logger = logger ?? NullLogger<OrdersController>.Instance;
    }
    [HttpPost("orders/buy-now")]
    [HasPermission(PermissionConstants.Orders.Create)]
    public async Task<IActionResult> CreateOrderBuyNow(
        [FromBody] BuyNowRequestDto request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey = null,
        CancellationToken cancellationToken = default)
    {
        var customerId = User.GetUserId();
        var result = _idempotencyService is not null
            ? await _idempotencyService.ExecuteAsync(
                customerId,
                idempotencyKey,
                "POST /api/orders/buy-now",
                request,
                () => _orderService.BuyNowAsync(customerId, request),
                cancellationToken)
            : await _orderService.BuyNowAsync(customerId, request);
        if (!result.IsSuccess)
        {
            return result.ToActionResult();
        }
        return CreatedAtAction(nameof(GetOrderDetail),new { orderId = result.Data!.OrderId},result);
    }

    [HttpPost("orders/checkout")]
    [HasPermission(PermissionConstants.Orders.Create)]
    public async Task<IActionResult> CheckoutCartItems(
        [FromBody] CheckoutRequestDto request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey = null,
        CancellationToken cancellationToken = default)
    {
        var customerId = User.GetUserId();
        var result = _idempotencyService is not null
            ? await _idempotencyService.ExecuteAsync(
                customerId,
                idempotencyKey,
                "POST /api/orders/checkout",
                request,
                () => _orderService.CheckoutAsync(customerId, request),
                cancellationToken)
            : await _orderService.CheckoutAsync(customerId, request);
        if (!result.IsSuccess)
        {
            return result.ToActionResult();
        }
        return CreatedAtAction(nameof(GetOrderDetail),new { orderId = result.Data!.OrderId},result);
    }

    [HttpPost("orders/direct")]
    [HasPermission(PermissionConstants.Orders.Create)]
    public async Task<IActionResult> CreateDirectOrder(
        [FromBody] DirectOrderRequestDto request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey = null,
        CancellationToken cancellationToken = default)
    {
        var customerId = User.GetUserId();
        var result = _idempotencyService is not null
            ? await _idempotencyService.ExecuteAsync(
                customerId,
                idempotencyKey,
                "POST /api/orders/direct",
                request,
                () => _orderService.CreateDirectOrderAsync(customerId, request),
                cancellationToken)
            : await _orderService.CreateDirectOrderAsync(customerId, request);
        if (!result.IsSuccess)
        {
            return result.ToActionResult();
        }
        return CreatedAtAction(nameof(GetOrderDetail), new { orderId = result.Data!.OrderId }, result);
    }

    [HttpGet("orders/shipping-fee")]
    [HasPermission(PermissionConstants.Orders.View)]
    public async Task<IActionResult> CalculateShippingFee(
        [FromQuery] Guid addressId,
        [FromQuery] Guid restaurantId,
        [FromQuery] decimal subtotal = 0,
        [FromQuery] string serviceType = "Standard")
    {
        if (subtotal < 0)
            return BadRequest(new { ErrorCode = "INVALID_SUBTOTAL", Message = "Subtotal không thể nhỏ hơn 0." });

        var result = await _orderService.CalculateShippingFeeAsync(addressId, restaurantId, subtotal, serviceType);
        return result.ToActionResult();
    }

    [HttpGet("orders/history")]
    [HasPermission(PermissionConstants.Orders.ViewHistory)]
    public async Task<IActionResult> GetMyOrderHistory([FromQuery] int page = 1, [FromQuery] int pageSize = 10)
    {
        var customerId = User.GetUserId();
         var result = await _orderService.GetMyOrderAsync(customerId, page, pageSize);
        return result.ToActionResult();
    }
    [HttpGet("orders/{orderId}")]
    [HasPermission(PermissionConstants.Orders.View)]
    public async Task<IActionResult> GetOrderDetail(Guid orderId)
    {
        var customerId = User.GetUserId();
        var roles = User.FindAll(ClaimTypes.Role).Select(r => r.Value).ToList();
        _logger.LogDebug("Fetching order detail for OrderId={OrderId}, UserId={UserId}", orderId, customerId);
        
        var result = await _orderService.GetOrderDetailAsync(customerId,roles,orderId);
        if (!result.IsSuccess)
        {
            _logger.LogWarning(
                "Failed to fetch order detail for OrderId={OrderId}, UserId={UserId}, ErrorCode={ErrorCode}",
                orderId,
                customerId,
                result.ErrorCode);
        }
        return result.ToActionResult();
    }
    [HttpGet("orders/{orderId}/tracking")]
    [HasPermission(PermissionConstants.Orders.View)]
    public async Task<IActionResult> GetOrderTracking(Guid orderId, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        var roles = User.FindAll(ClaimTypes.Role).Select(r => r.Value).ToList();
        var result = await _trackingService.GetOrderTrackingAsync(userId, roles, orderId, cancellationToken);
        return result.ToActionResult();
    }

    [HttpPost("orders/{orderId}/retry-dispatch")]
    [HasPermission(PermissionConstants.Orders.RetryDispatch)]
    public async Task<IActionResult> RetryDispatch(Guid orderId, CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        var roles = User.FindAll(ClaimTypes.Role).Select(r => r.Value).ToList();
        var result = await _automationService.RetryDispatchAsync(orderId, userId, roles, cancellationToken);
        return result.ToActionResult();
    }

    [HttpPost("orders/{orderId}/cancel")]
    [HasPermission(PermissionConstants.Orders.Cancel)]
    public async Task<IActionResult> CancelOrderByCustomer(Guid orderId, [FromBody] CancelOrderRequestDto request)
    {
        var customerId = User.GetUserId();
        var result = await _orderService.CancelOrderByCustomerAsync(customerId,orderId,request);
        return result.ToActionResult();
    }

    [HttpPost("orders/{orderId}/retry-vnpay")]
    [HasPermission(PermissionConstants.Orders.Create)]
    public async Task<IActionResult> RetryVnPayPayment(Guid orderId, CancellationToken cancellationToken)
    {
        var customerId = User.GetUserId();
        var result = await _orderService.RetryVnPayPaymentAsync(customerId, orderId, cancellationToken);
        return result.ToActionResult();
    }
    [HttpPost("orders/{orderId}/respond-proposal")]
    [HasPermission(PermissionConstants.Orders.RespondToProposal)]
    public async Task<IActionResult> RespondToProposal(Guid orderId , [FromBody] OrderProposalResponseDto request)
    {
        var customerId = User.GetUserId();
        var result = await _orderService.RespondToProposalAsync(customerId,orderId,request);
        return result.ToActionResult();
    }
    
    [HttpGet("admin/orders")]
    [HasPermission(PermissionConstants.Orders.ViewAll)]
    public async Task<IActionResult> GetAdminOrder([FromQuery] OrderFilterModel filter)
    {
        var result = await _orderService.GetOrderAdminAsync(filter);
        return result.ToActionResult();
    }
    [HttpPost("admin/orders/{orderId}/confirm")]
    [HasPermission(PermissionConstants.Orders.ConfirmOrder)]
    public async Task<IActionResult> ConfirmOrder(Guid orderId, [FromQuery] int? prepMinutes = null)
    {
        var adminId = User.GetUserId();
        var result = await _orderService.ConfirmOrderAsync(adminId, orderId, prepMinutes);
        return result.ToActionResult();
    }
    [HttpPost("admin/orders/{orderId}/out-of-stock")]
    [HasPermission(PermissionConstants.Orders.OutOfStock)]
    public async Task<IActionResult> OutOfStock(Guid orderId, [FromBody] OutOfStockRequest request)
    {
        var adminId = User.GetUserId();
        var result = await _orderService.OutOfStockAsync(adminId,orderId,request);
        return result.ToActionResult();
    }
    [HttpPost("admin/orders/{orderId}/start-preparing")]
    [HasPermission(PermissionConstants.Orders.StartPreparing)]
    public async Task<IActionResult> StartPreparing(Guid orderId)
    {
        var adminId = User.GetUserId();
        var result = await _orderService.StartPreparingAsync(adminId,orderId);
        return result.ToActionResult();
    }
    [HttpPost("admin/orders/{orderId}/final-preparing")]
    [HasPermission(PermissionConstants.Orders.MarkAsReady)]
    public async Task<IActionResult> MarkAsReady(Guid orderId)
    {
        var adminId = User.GetUserId();
        var result = await _orderService.MarkAsReadyAsync(adminId,orderId);
        return result.ToActionResult();
    }

    /// <summary>
    /// Mark order as delivered (Shipper)
    /// </summary>
    [HttpPut("shipper/orders/{orderId}/delivered")]
    [HasPermission(PermissionConstants.Orders.MarkAsDelivered)]
    public async Task<IActionResult> MarkAsDelivered(Guid orderId)
    {
        var shipperId = User.GetUserId();
        var result = await _orderService.MarkAsDeliveredAsync(shipperId, orderId);
        return result.ToActionResult();
    }
    
    [HttpPost("admin/orders/{orderId}/cancel")]
    [HasPermission(PermissionConstants.Orders.CancelByAdmin)]
    public async Task<IActionResult> CancelByAdmin(Guid orderId, [FromBody] CancelOrderRequestDto request)
    {
        var adminId = User.GetUserId();
        var result = await _orderService.CancelOrderByAdminAsync(adminId,orderId,request);
        return result.ToActionResult();
    }

    [HttpPost("admin/orders/{orderId}/assign-shipper")]
    [HasPermission(PermissionConstants.Orders.AssignShipper)]
    public async Task<IActionResult> AssignShipper(Guid orderId, [FromBody] AssignShipperRequestDto request)
    {
        var adminId = User.GetUserId();
        var result = await _orderService.AssignShipperAsync(adminId, orderId, request.ShipperId);
        return result.ToActionResult();
    }
}