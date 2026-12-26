using FoodDelivery.DTOs.Finance;
using FoodDelivery.Entities;
using FoodDelivery.Service.Interfaces.IFinance;

namespace FoodDelivery.Service.Implements.Finance;

/// <summary>
/// Tính toán công thức chia doanh thu chuẩn cho 1 đơn hàng hoàn thành:
/// - Hoa hồng nhà hàng = round(Subtotal * RestaurantCommissionRate)
/// - Chiết khấu ship   = round(ShippingFee * ShipperCommissionRate)
/// - Phí nền tảng      = settings.PlatformFeePerOrder
/// - Trợ giá Voucher   = nếu Voucher thuộc scope Platform thì Sàn chịu phần giảm giá; nếu scope Restaurant thì Quán chịu.
/// - Quán thực nhận    = max(0, Subtotal - RestaurantCommission - RestaurantVoucherDiscount)
/// - Shipper thực nhận = max(0, ShippingFee - ShipperCommission)
/// - Sàn thực thu      = RestaurantCommission + ShipperCommission + PlatformFee - PlatformVoucherSubsidy
/// </summary>
public sealed class StandardOrderSettlementCalculator : IOrderSettlementCalculator
{
    public OrderSettlementCalculation Calculate(Order order, PlatformWallet settings)
    {
        var subtotal = Math.Max(0m, order.Subtotal);
        var shippingFee = Math.Max(0m, order.ShippingFee);
        var foodDiscount = Math.Max(0m, order.FoodDiscountAmount);
        var shippingDiscount = Math.Max(0m, order.ShippingDiscountAmount);
        var totalVoucherDiscount = foodDiscount + shippingDiscount;

        var isRestaurantVoucher = order.Voucher is not null && order.Voucher.Scope == VoucherScope.Restaurant;
        var restaurantVoucherCost = isRestaurantVoucher ? foodDiscount : 0m;
        var platformVoucherSubsidy = isRestaurantVoucher ? shippingDiscount : totalVoucherDiscount;

        var restaurantRate = Math.Clamp(settings.RestaurantCommissionRate, 0m, 0.50m);
        var shipperRate = Math.Clamp(settings.ShipperCommissionRate, 0m, 0.50m);
        var platformFee = order.PlatformFee > 0m ? order.PlatformFee : Math.Max(0m, settings.PlatformFeePerOrder);

        var restaurantCommission = Math.Round(subtotal * restaurantRate, 0, MidpointRounding.AwayFromZero);
        var shipperCommission = Math.Round(shippingFee * shipperRate, 0, MidpointRounding.AwayFromZero);

        var restaurantNetPayout = Math.Max(0m, subtotal - restaurantCommission - restaurantVoucherCost);
        var shipperNetPayout = Math.Max(0m, shippingFee - shipperCommission);
        var platformNetRevenue = restaurantCommission + shipperCommission + platformFee - platformVoucherSubsidy;

        return new OrderSettlementCalculation(
            OrderSubtotal: subtotal,
            ShippingFee: shippingFee,
            PlatformFee: platformFee,
            VoucherDiscountTotal: totalVoucherDiscount,
            PlatformVoucherSubsidy: platformVoucherSubsidy,
            RestaurantCommissionRate: restaurantRate,
            ShipperCommissionRate: shipperRate,
            RestaurantCommissionAmount: restaurantCommission,
            ShipperCommissionAmount: shipperCommission,
            RestaurantNetPayout: restaurantNetPayout,
            ShipperNetPayout: shipperNetPayout,
            PlatformNetRevenue: platformNetRevenue);
    }
}
