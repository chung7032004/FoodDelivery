using FoodDelivery.Common;
using FoodDelivery.DTOs.Finance;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Interfaces;
using FoodDelivery.Service.Interfaces.IFinance;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Service.Implements.Finance;

/// <summary>
/// Đối soát doanh thu tự động &amp; idempotent khi đơn hàng đạt trạng thái Completed.
/// - Cộng chi tiết từng dòng thu/chi vào Quỹ Nền tảng chung (PlatformWallet + PlatformTransactions).
/// - Ủy quyền hạch toán Ví Chủ Quán &amp; Ví Shipper cho IOrderPartnerSettlementStrategy (Online vs COD).
/// - Chống đối soát trùng lặp nhờ Unique Index OrderSettlements(OrderId).
/// </summary>
public sealed class OrderSettlementService : IOrderSettlementService
{
    private readonly FoodContext _context;
    private readonly IPlatformWalletRepository _platformWalletRepository;
    private readonly IOrderSettlementCalculator _calculator;
    private readonly IReadOnlyList<IOrderPartnerSettlementStrategy> _partnerStrategies;
    private readonly IUnitOfWork _unitOfWork;

    public OrderSettlementService(
        FoodContext context,
        IPlatformWalletRepository platformWalletRepository,
        IOrderSettlementCalculator calculator,
        IWalletService walletService,
        IUnitOfWork unitOfWork,
        IEnumerable<IOrderPartnerSettlementStrategy>? partnerStrategies = null)
    {
        _context = context;
        _platformWalletRepository = platformWalletRepository;
        _calculator = calculator;
        _unitOfWork = unitOfWork;
        _partnerStrategies = partnerStrategies?.ToList() ?? new List<IOrderPartnerSettlementStrategy>
        {
            new OnlinePartnerSettlementStrategy(context, walletService),
            new CodPartnerSettlementStrategy(context, walletService)
        };
    }

    public async Task<Result<OrderSettlementDto?>> SettleOrderAsync(
        Guid orderId,
        Guid? actorUserId = null,
        CancellationToken cancellationToken = default)
    {
        var existing = await _platformWalletRepository.GetSettlementByOrderIdAsync(orderId, cancellationToken);
        if (existing is not null)
            return Result<OrderSettlementDto?>.Success(MapToDto(existing));

        var order = await _context.Orders
            .Include(o => o.OrderDetail)
            .Include(o => o.Restaurant)
            .Include(o => o.Voucher)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

        if (order is null || order.OrderDetail is null)
            return HttpErrors.NotFound<OrderSettlementDto?>("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng để đối soát.");

        if (order.OrderDetail.Status != OrderStatus.Completed)
            return Result<OrderSettlementDto?>.Success(null);

        await using var transaction = await _unitOfWork.BeginTransactionIfNotExistsAsync(cancellationToken);

        if (await _platformWalletRepository.HasSettlementForOrderAsync(orderId, cancellationToken))
        {
            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);
            var already = await _platformWalletRepository.GetSettlementByOrderIdAsync(orderId, cancellationToken);
            return Result<OrderSettlementDto?>.Success(already is null ? null : MapToDto(already));
        }

        var treasury = await _platformWalletRepository.GetOrCreateTreasuryAsync(cancellationToken);
        var calc = _calculator.Calculate(order, treasury);
        var now = DateTime.UtcNow;

        var partnerStrategy = _partnerStrategies.FirstOrDefault(s => s.CanHandle(order.OrderDetail.PaymentMethod))
            ?? throw new InvalidOperationException(
                $"Không tìm thấy chiến lược đối soát đối tác cho phương thức thanh toán {order.OrderDetail.PaymentMethod}.");

        var partnerOutcome = await partnerStrategy.SettlePartnersAsync(order, calc, cancellationToken);

        var settlement = new OrderSettlement
        {
            OrderId = order.Id,
            OrderCode = order.OrderCode,
            RestaurantId = order.RestaurantId,
            ShipperId = order.OrderDetail.ShipperId,
            PaymentMethod = order.OrderDetail.PaymentMethod,
            OrderSubtotal = calc.OrderSubtotal,
            ShippingFee = calc.ShippingFee,
            PlatformFee = calc.PlatformFee,
            VoucherDiscountTotal = calc.VoucherDiscountTotal,
            PlatformVoucherSubsidy = calc.PlatformVoucherSubsidy,
            RestaurantCommissionRate = calc.RestaurantCommissionRate,
            ShipperCommissionRate = calc.ShipperCommissionRate,
            RestaurantCommissionAmount = calc.RestaurantCommissionAmount,
            ShipperCommissionAmount = calc.ShipperCommissionAmount,
            RestaurantNetPayout = calc.RestaurantNetPayout,
            ShipperNetPayout = calc.ShipperNetPayout,
            PlatformNetRevenue = calc.PlatformNetRevenue,
            ShipperCodDeductionAmount = partnerOutcome.ShipperCodDeductionAmount,
            PartnerWalletsCredited = partnerOutcome.PartnerWalletsCredited,
            SettledAt = now,
            SettledByUserId = actorUserId
        };

        await _platformWalletRepository.AddSettlementAsync(settlement, cancellationToken);

        if (calc.RestaurantCommissionAmount > 0)
        {
            await AppendTreasuryTransactionAsync(
                treasury,
                order,
                PlatformTransactionType.RestaurantCommission,
                calc.RestaurantCommissionAmount,
                $"Hoa hồng quán ({calc.RestaurantCommissionRate:P0}) từ đơn #{order.OrderCode}.",
                actorUserId,
                now,
                cancellationToken);
            treasury.TotalRestaurantCommission += calc.RestaurantCommissionAmount;
        }

        if (calc.ShipperCommissionAmount > 0)
        {
            await AppendTreasuryTransactionAsync(
                treasury,
                order,
                PlatformTransactionType.ShipperCommission,
                calc.ShipperCommissionAmount,
                $"Chiết khấu phí giao hàng ({calc.ShipperCommissionRate:P0}) từ đơn #{order.OrderCode}.",
                actorUserId,
                now,
                cancellationToken);
            treasury.TotalShipperCommission += calc.ShipperCommissionAmount;
        }

        if (calc.PlatformFee > 0)
        {
            await AppendTreasuryTransactionAsync(
                treasury,
                order,
                PlatformTransactionType.PlatformFee,
                calc.PlatformFee,
                $"Phí nền tảng từ đơn #{order.OrderCode}.",
                actorUserId,
                now,
                cancellationToken);
            treasury.TotalPlatformFee += calc.PlatformFee;
        }

        if (calc.PlatformVoucherSubsidy > 0)
        {
            await AppendTreasuryTransactionAsync(
                treasury,
                order,
                PlatformTransactionType.VoucherSubsidy,
                -calc.PlatformVoucherSubsidy,
                $"Trợ giá voucher sàn ({order.VoucherCode ?? "N/A"}) cho đơn #{order.OrderCode}.",
                actorUserId,
                now,
                cancellationToken);
            treasury.TotalVoucherSubsidy += calc.PlatformVoucherSubsidy;
        }

        treasury.UpdatedAt = now;
        treasury.RowVersion++;

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);

        settlement.Order = order;
        return Result<OrderSettlementDto?>.Success(MapToDto(settlement));
    }

    private async Task AppendTreasuryTransactionAsync(
        PlatformWallet treasury,
        Order order,
        PlatformTransactionType type,
        decimal signedAmount,
        string description,
        Guid? performedByAdminId,
        DateTime timestamp,
        CancellationToken cancellationToken)
    {
        treasury.Balance += signedAmount;

        var entry = new PlatformTransaction
        {
            PlatformWalletId = treasury.Id,
            OrderId = order.Id,
            OrderCode = order.OrderCode,
            Type = type,
            Amount = signedAmount,
            BalanceAfter = treasury.Balance,
            Description = description,
            PerformedByAdminId = performedByAdminId,
            CreatedAt = timestamp
        };

        await _platformWalletRepository.AddTransactionAsync(entry, cancellationToken);
    }

    internal static OrderSettlementDto MapToDto(OrderSettlement settlement) => new(
        Id: settlement.Id,
        OrderId: settlement.OrderId,
        OrderCode: settlement.OrderCode,
        RestaurantId: settlement.RestaurantId,
        RestaurantName: settlement.Order?.Restaurant?.Name ?? string.Empty,
        ShipperId: settlement.ShipperId,
        PaymentMethod: settlement.PaymentMethod.ToString(),
        OrderSubtotal: settlement.OrderSubtotal,
        ShippingFee: settlement.ShippingFee,
        PlatformFee: settlement.PlatformFee,
        VoucherDiscountTotal: settlement.VoucherDiscountTotal,
        PlatformVoucherSubsidy: settlement.PlatformVoucherSubsidy,
        RestaurantCommissionRate: settlement.RestaurantCommissionRate,
        ShipperCommissionRate: settlement.ShipperCommissionRate,
        RestaurantCommissionAmount: settlement.RestaurantCommissionAmount,
        ShipperCommissionAmount: settlement.ShipperCommissionAmount,
        RestaurantNetPayout: settlement.RestaurantNetPayout,
        ShipperNetPayout: settlement.ShipperNetPayout,
        PlatformNetRevenue: settlement.PlatformNetRevenue,
        ShipperCodDeductionAmount: settlement.ShipperCodDeductionAmount,
        PartnerWalletsCredited: settlement.PartnerWalletsCredited,
        SettledAt: new DateTimeOffset(DateTime.SpecifyKind(settlement.SettledAt, DateTimeKind.Utc)));
}
