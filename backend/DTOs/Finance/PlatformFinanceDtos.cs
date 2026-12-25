using FoodDelivery.Entities;

namespace FoodDelivery.DTOs.Finance;

public sealed record PlatformFinanceSummaryDto(
    Guid WalletId,
    string WalletCode,
    decimal Balance,
    decimal TotalRestaurantCommission,
    decimal TotalShipperCommission,
    decimal TotalPlatformFee,
    decimal TotalVoucherSubsidy,
    decimal TotalWithdrawn,
    decimal TotalSettledGmv,
    decimal TotalRestaurantNetPayout,
    decimal TotalShipperNetPayout,
    decimal TotalPlatformNetRevenue,
    int SettledOrderCount,
    int UnsettledCompletedOrderCount,
    decimal RestaurantCommissionRate,
    decimal ShipperCommissionRate,
    decimal PlatformFeePerOrder,
    DateTimeOffset UpdatedAt,
    Guid? UpdatedByAdminId,
    string? UpdatedByAdminName);

public sealed record PlatformTransactionDto(
    Guid Id,
    Guid? OrderId,
    string? OrderCode,
    string Type,
    decimal Amount,
    decimal BalanceAfter,
    string Description,
    Guid? PerformedByAdminId,
    string? PerformedByAdminName,
    DateTimeOffset CreatedAt);

public sealed record OrderSettlementDto(
    Guid Id,
    Guid OrderId,
    string OrderCode,
    Guid RestaurantId,
    string RestaurantName,
    Guid? ShipperId,
    string PaymentMethod,
    decimal OrderSubtotal,
    decimal ShippingFee,
    decimal PlatformFee,
    decimal VoucherDiscountTotal,
    decimal PlatformVoucherSubsidy,
    decimal RestaurantCommissionRate,
    decimal ShipperCommissionRate,
    decimal RestaurantCommissionAmount,
    decimal ShipperCommissionAmount,
    decimal RestaurantNetPayout,
    decimal ShipperNetPayout,
    decimal PlatformNetRevenue,
    bool PartnerWalletsCredited,
    DateTimeOffset SettledAt);

public sealed class UpdatePlatformFinanceSettingsRequest
{
    public decimal RestaurantCommissionRate { get; set; }
    public decimal ShipperCommissionRate { get; set; }
    public decimal PlatformFeePerOrder { get; set; }
}

public sealed class PlatformWalletWithdrawRequest
{
    public decimal Amount { get; set; }
    public string Description { get; set; } = string.Empty;
}

public sealed record BackfillSettlementsResponseDto(
    int SettledCount,
    int SkippedCount,
    decimal AddedPlatformNetRevenue);

public sealed record OrderSettlementCalculation(
    decimal OrderSubtotal,
    decimal ShippingFee,
    decimal PlatformFee,
    decimal VoucherDiscountTotal,
    decimal PlatformVoucherSubsidy,
    decimal RestaurantCommissionRate,
    decimal ShipperCommissionRate,
    decimal RestaurantCommissionAmount,
    decimal ShipperCommissionAmount,
    decimal RestaurantNetPayout,
    decimal ShipperNetPayout,
    decimal PlatformNetRevenue);
