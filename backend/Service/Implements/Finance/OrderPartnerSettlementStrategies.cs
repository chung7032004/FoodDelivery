using FoodDelivery.DTOs.Finance;
using FoodDelivery.Entities;
using FoodDelivery.Service.Interfaces;
using FoodDelivery.Service.Interfaces.IFinance;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Service.Implements.Finance;

/// <summary>
/// Chiến lược đối soát cho đơn thanh toán Online (VNPay / Ví nội bộ / Thẻ / MoMo):
/// Sàn đã giữ 100% tiền khách trả nên cộng trực tiếp phần thực nhận vào Ví Chủ Quán và Ví Shipper.
/// </summary>
public sealed class OnlinePartnerSettlementStrategy : IOrderPartnerSettlementStrategy
{
    private readonly FoodContext _context;
    private readonly IWalletService _walletService;

    public OnlinePartnerSettlementStrategy(FoodContext context, IWalletService walletService)
    {
        _context = context;
        _walletService = walletService;
    }

    public bool CanHandle(PaymentMethod paymentMethod) => paymentMethod != PaymentMethod.Cash;

    public async Task<PartnerSettlementOutcome> SettlePartnersAsync(
        Order order,
        OrderSettlementCalculation calc,
        CancellationToken cancellationToken = default)
    {
        if (order.Restaurant is not null && calc.RestaurantNetPayout > 0)
        {
            await _walletService.CreditAsync(
                order.Restaurant.OwnerId,
                calc.RestaurantNetPayout,
                WalletTransactionType.RestaurantPayout,
                order.Id,
                $"Đối soát doanh thu quán từ đơn #{order.OrderCode} (đã trừ hoa hồng sàn).",
                cancellationToken);
        }

        if (order.OrderDetail?.ShipperId is Guid shipperId && calc.ShipperNetPayout > 0)
        {
            var shipperUserId = await _context.Shippers
                .AsNoTracking()
                .Where(s => s.Id == shipperId)
                .Select(s => (Guid?)s.UserId)
                .FirstOrDefaultAsync(cancellationToken);

            if (shipperUserId.HasValue)
            {
                await _walletService.CreditAsync(
                    shipperUserId.Value,
                    calc.ShipperNetPayout,
                    WalletTransactionType.ShipperPayout,
                    order.Id,
                    $"Thu nhập giao hàng đơn #{order.OrderCode} (đã trừ chiết khấu sàn).",
                    cancellationToken);
            }
        }

        return new PartnerSettlementOutcome(
            PartnerWalletsCredited: true,
            ShipperCodDeductionAmount: 0m);
    }
}

/// <summary>
/// Chiến lược đối soát chuẩn GrabFood / ShopeeFood cho đơn COD (Tiền mặt):
/// - Quán KHÔNG thu tiền mặt từ Shipper mà nhận đủ RestaurantNetPayout trực tiếp vào Ví Chủ Quán.
/// - Shipper thu 100% tiền mặt (Order.TotalAmount) từ khách, giữ lại ShipperNetPayout tiền công ship,
///   và bị khấu trừ ngay phần tiền thu hộ (TotalAmount - ShipperNetPayout) khỏi Ví Ký quỹ Shipper.
/// </summary>
public sealed class CodPartnerSettlementStrategy : IOrderPartnerSettlementStrategy
{
    private readonly FoodContext _context;
    private readonly IWalletService _walletService;

    public CodPartnerSettlementStrategy(FoodContext context, IWalletService walletService)
    {
        _context = context;
        _walletService = walletService;
    }

    public bool CanHandle(PaymentMethod paymentMethod) => paymentMethod == PaymentMethod.Cash;

    public async Task<PartnerSettlementOutcome> SettlePartnersAsync(
        Order order,
        OrderSettlementCalculation calc,
        CancellationToken cancellationToken = default)
    {
        // 1. Quán luôn nhận phần thực nhận qua Ví Chủ Quán
        if (order.Restaurant is not null && calc.RestaurantNetPayout > 0)
        {
            await _walletService.CreditAsync(
                order.Restaurant.OwnerId,
                calc.RestaurantNetPayout,
                WalletTransactionType.RestaurantPayout,
                order.Id,
                $"Đối soát doanh thu quán từ đơn COD #{order.OrderCode} (Sàn đảm bảo chi trả qua ví).",
                cancellationToken);
        }

        // 2. Khấu trừ từ Ví Shipper phần tiền mặt thu hộ của Quán + Sàn
        var codDeduction = Math.Max(0m, order.TotalAmount - calc.ShipperNetPayout);
        if (order.OrderDetail?.ShipperId is Guid shipperId && codDeduction > 0)
        {
            var shipperUserId = await _context.Shippers
                .AsNoTracking()
                .Where(s => s.Id == shipperId)
                .Select(s => (Guid?)s.UserId)
                .FirstOrDefaultAsync(cancellationToken);

            if (shipperUserId.HasValue)
            {
                await _walletService.DebitAllowNegativeAsync(
                    shipperUserId.Value,
                    codDeduction,
                    WalletTransactionType.CodSettlementDeduction,
                    order.Id,
                    $"Khấu trừ tiền thu hộ COD đơn #{order.OrderCode} (thu khách {order.TotalAmount:N0}đ - công ship {calc.ShipperNetPayout:N0}đ).",
                    cancellationToken);
            }
        }
        else if (order.OrderDetail?.ShipperId is Guid rewardShipperId && order.TotalAmount < calc.ShipperNetPayout)
        {
            // Trường hợp đặc biệt: voucher giảm sâu khiến khách trả tiền mặt ít hơn tiền công ship -> bù phần thiếu vào ví Shipper
            var shipperTopUp = calc.ShipperNetPayout - order.TotalAmount;
            var shipperUserId = await _context.Shippers
                .AsNoTracking()
                .Where(s => s.Id == rewardShipperId)
                .Select(s => (Guid?)s.UserId)
                .FirstOrDefaultAsync(cancellationToken);

            if (shipperUserId.HasValue && shipperTopUp > 0)
            {
                await _walletService.CreditAsync(
                    shipperUserId.Value,
                    shipperTopUp,
                    WalletTransactionType.ShipperPayout,
                    order.Id,
                    $"Bù thu nhập giao hàng đơn COD #{order.OrderCode} (áp dụng khuyến mãi).",
                    cancellationToken);
            }
        }

        return new PartnerSettlementOutcome(
            PartnerWalletsCredited: true,
            ShipperCodDeductionAmount: codDeduction);
    }
}
