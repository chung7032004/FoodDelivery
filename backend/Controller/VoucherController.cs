using FoodDelivery.DTOs.Voucher;
using FoodDelivery.Extensions;
using FoodDelivery.Service.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PermissionConstants = FoodDelivery.Constants.Permissions;

namespace FoodDelivery.Controllers;

[ApiController]
[Route("api/vouchers")]
public sealed class VoucherController : ControllerBase
{
    private readonly IVoucherService _voucherService;

    public VoucherController(IVoucherService voucherService)
    {
        _voucherService = voucherService;
    }

    // ─── Public & Customer endpoints ──────────────────────────────────────────

    [AllowAnonymous]
    [HttpGet("public")]
    public async Task<IActionResult> GetPublicPromotions(
        [FromQuery] Guid? restaurantId = null,
        [FromQuery] VoucherDiscountType? discountType = null,
        CancellationToken cancellationToken = default)
    {
        var result = await _voucherService.GetPublicPromotionsAsync(restaurantId, discountType, cancellationToken);
        return result.ToActionResult();
    }

    [HasPermission(PermissionConstants.Vouchers.Apply)]
    [HttpGet("available")]
    public async Task<IActionResult> GetAvailableForCheckout(
        [FromQuery] Guid restaurantId,
        [FromQuery] decimal subtotal,
        [FromQuery] decimal shippingFee = 0,
        CancellationToken cancellationToken = default)
    {
        var result = await _voucherService.GetAvailableForCheckoutAsync(
            User.GetUserId(), restaurantId, subtotal, shippingFee, cancellationToken);
        return result.ToActionResult();
    }

    [HasPermission(PermissionConstants.Vouchers.Apply)]
    [HttpPost("preview")]
    public async Task<IActionResult> Preview(
        [FromBody] VoucherPreviewRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var result = await _voucherService.PreviewAsync(User.GetUserId(), request, cancellationToken);
        return result.ToActionResult();
    }

    // ─── Admin endpoints ──────────────────────────────────────────────────────

    [HasPermission(PermissionConstants.Vouchers.ManagePlatform)]
    [HttpGet("/api/admin/vouchers")]
    public async Task<IActionResult> GetAdminVouchers(
        [FromQuery] string? search = null,
        [FromQuery] VoucherScope? scope = null,
        [FromQuery] VoucherDiscountType? discountType = null,
        [FromQuery] bool? isActive = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await _voucherService.GetAdminVouchersAsync(
            search, scope, discountType, isActive, page, pageSize, cancellationToken);
        return result.ToActionResult();
    }

    [HasPermission(PermissionConstants.Vouchers.ManagePlatform)]
    [HttpPost("/api/admin/vouchers")]
    public async Task<IActionResult> CreateAdminVoucher(
        [FromBody] CreateVoucherDto request,
        CancellationToken cancellationToken = default)
    {
        var result = await _voucherService.CreatePlatformVoucherAsync(User.GetUserId(), request, cancellationToken);
        return result.ToActionResult();
    }

    [HasPermission(PermissionConstants.Vouchers.ManagePlatform)]
    [HttpPut("/api/admin/vouchers/{voucherId:guid}")]
    public async Task<IActionResult> UpdateAdminVoucher(
        Guid voucherId,
        [FromBody] UpdateVoucherDto request,
        CancellationToken cancellationToken = default)
    {
        var result = await _voucherService.UpdateAdminVoucherAsync(voucherId, request, cancellationToken);
        return result.ToActionResult();
    }

    [HasPermission(PermissionConstants.Vouchers.ManagePlatform)]
    [HttpPatch("/api/admin/vouchers/{voucherId:guid}/toggle")]
    public async Task<IActionResult> ToggleAdminVoucher(
        Guid voucherId,
        CancellationToken cancellationToken = default)
    {
        var result = await _voucherService.ToggleAdminVoucherAsync(voucherId, cancellationToken);
        return result.ToActionResult();
    }

    [HasPermission(PermissionConstants.Vouchers.ManagePlatform)]
    [HttpDelete("/api/admin/vouchers/{voucherId:guid}")]
    public async Task<IActionResult> DeleteAdminVoucher(
        Guid voucherId,
        CancellationToken cancellationToken = default)
    {
        var result = await _voucherService.DeleteAdminVoucherAsync(voucherId, cancellationToken);
        return result.ToActionResult();
    }

    // ─── Restaurant endpoints ─────────────────────────────────────────────────

    [HasPermission(PermissionConstants.Vouchers.ViewRestaurant)]
    [HttpGet("/api/restaurant/vouchers")]
    public async Task<IActionResult> GetRestaurantVouchers(
        [FromQuery] string? search = null,
        [FromQuery] VoucherDiscountType? discountType = null,
        [FromQuery] bool? isActive = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await _voucherService.GetRestaurantVouchersAsync(
            User.GetUserId(), search, discountType, isActive, page, pageSize, cancellationToken);
        return result.ToActionResult();
    }

    [HasPermission(PermissionConstants.Vouchers.ManageRestaurant)]
    [HttpPost("/api/restaurant/vouchers")]
    public async Task<IActionResult> CreateRestaurantVoucher(
        [FromBody] CreateVoucherDto request,
        CancellationToken cancellationToken = default)
    {
        var result = await _voucherService.CreateRestaurantVoucherAsync(User.GetUserId(), request, cancellationToken);
        return result.ToActionResult();
    }

    [HasPermission(PermissionConstants.Vouchers.ManageRestaurant)]
    [HttpPut("/api/restaurant/vouchers/{voucherId:guid}")]
    public async Task<IActionResult> UpdateRestaurantVoucher(
        Guid voucherId,
        [FromBody] UpdateVoucherDto request,
        CancellationToken cancellationToken = default)
    {
        var result = await _voucherService.UpdateRestaurantVoucherAsync(
            User.GetUserId(), voucherId, request, cancellationToken);
        return result.ToActionResult();
    }

    [HasPermission(PermissionConstants.Vouchers.ManageRestaurant)]
    [HttpPatch("/api/restaurant/vouchers/{voucherId:guid}/toggle")]
    public async Task<IActionResult> ToggleRestaurantVoucher(
        Guid voucherId,
        CancellationToken cancellationToken = default)
    {
        var result = await _voucherService.ToggleRestaurantVoucherAsync(User.GetUserId(), voucherId, cancellationToken);
        return result.ToActionResult();
    }

    [HasPermission(PermissionConstants.Vouchers.ManageRestaurant)]
    [HttpDelete("/api/restaurant/vouchers/{voucherId:guid}")]
    public async Task<IActionResult> DeleteRestaurantVoucher(
        Guid voucherId,
        CancellationToken cancellationToken = default)
    {
        var result = await _voucherService.DeleteRestaurantVoucherAsync(User.GetUserId(), voucherId, cancellationToken);
        return result.ToActionResult();
    }
}
