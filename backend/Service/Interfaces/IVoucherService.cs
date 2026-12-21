using FoodDelivery.Common;
using FoodDelivery.DTOs.Voucher;
using FoodDelivery.Entities;

namespace FoodDelivery.Service.Interfaces;

public interface IVoucherService
{
    Task<Result<PagedResponse<VoucherResponseDto>>> GetAdminVouchersAsync(
        string? search,
        VoucherScope? scope,
        VoucherDiscountType? discountType,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<VoucherResponseDto>> CreatePlatformVoucherAsync(
        Guid adminUserId,
        CreateVoucherDto request,
        CancellationToken cancellationToken = default);

    Task<Result<VoucherResponseDto>> UpdateAdminVoucherAsync(
        Guid voucherId,
        UpdateVoucherDto request,
        CancellationToken cancellationToken = default);

    Task<Result> ToggleAdminVoucherAsync(Guid voucherId, CancellationToken cancellationToken = default);

    Task<Result> DeleteAdminVoucherAsync(Guid voucherId, CancellationToken cancellationToken = default);

    Task<Result<PagedResponse<VoucherResponseDto>>> GetRestaurantVouchersAsync(
        Guid userId,
        string? search,
        VoucherDiscountType? discountType,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<Result<VoucherResponseDto>> CreateRestaurantVoucherAsync(
        Guid ownerUserId,
        CreateVoucherDto request,
        CancellationToken cancellationToken = default);

    Task<Result<VoucherResponseDto>> UpdateRestaurantVoucherAsync(
        Guid ownerUserId,
        Guid voucherId,
        UpdateVoucherDto request,
        CancellationToken cancellationToken = default);

    Task<Result> ToggleRestaurantVoucherAsync(
        Guid ownerUserId,
        Guid voucherId,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteRestaurantVoucherAsync(
        Guid ownerUserId,
        Guid voucherId,
        CancellationToken cancellationToken = default);

    Task<Result<List<VoucherResponseDto>>> GetPublicPromotionsAsync(
        Guid? restaurantId = null,
        VoucherDiscountType? discountType = null,
        CancellationToken cancellationToken = default);

    Task<Result<List<AvailableVoucherDto>>> GetAvailableForCheckoutAsync(
        Guid userId,
        Guid restaurantId,
        decimal subtotal,
        decimal shippingFee,
        CancellationToken cancellationToken = default);

    Task<Result<VoucherPreviewResponseDto>> PreviewAsync(
        Guid userId,
        VoucherPreviewRequestDto request,
        CancellationToken cancellationToken = default);

    Task<Result<AppliedVoucherResult>> ReserveAndApplyForOrderAsync(
        Guid userId,
        Guid orderId,
        string voucherCode,
        Guid restaurantId,
        decimal subtotal,
        decimal shippingFee,
        CancellationToken cancellationToken = default);

    Task RecalculateForOrderAsync(Order order, CancellationToken cancellationToken = default);

    Task ReleaseForOrderAsync(Guid orderId, CancellationToken cancellationToken = default);
}
