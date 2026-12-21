using FoodDelivery.Entities;
using FoodDelivery.Service.Interfaces.IVoucher;

namespace FoodDelivery.Service.Implements.Voucher;

public sealed class PercentageDiscountStrategy : IVoucherDiscountStrategy
{
    public VoucherDiscountType DiscountType => VoucherDiscountType.Percentage;

    public VoucherDiscountBreakdown Calculate(Entities.Voucher voucher, decimal subtotal, decimal shippingFee)
    {
        if (subtotal <= 0 || voucher.DiscountValue <= 0)
            return new VoucherDiscountBreakdown(0m, 0m);

        var raw = Math.Floor(subtotal * (voucher.DiscountValue / 100m));
        if (voucher.MaxDiscountAmount.HasValue && voucher.MaxDiscountAmount.Value > 0)
            raw = Math.Min(raw, voucher.MaxDiscountAmount.Value);

        var foodDiscount = Math.Clamp(raw, 0m, subtotal);
        return new VoucherDiscountBreakdown(foodDiscount, 0m);
    }
}

public sealed class FixedAmountDiscountStrategy : IVoucherDiscountStrategy
{
    public VoucherDiscountType DiscountType => VoucherDiscountType.FixedAmount;

    public VoucherDiscountBreakdown Calculate(Entities.Voucher voucher, decimal subtotal, decimal shippingFee)
    {
        if (subtotal <= 0 || voucher.DiscountValue <= 0)
            return new VoucherDiscountBreakdown(0m, 0m);

        var foodDiscount = Math.Clamp(Math.Floor(voucher.DiscountValue), 0m, subtotal);
        return new VoucherDiscountBreakdown(foodDiscount, 0m);
    }
}

public sealed class FreeShipDiscountStrategy : IVoucherDiscountStrategy
{
    public VoucherDiscountType DiscountType => VoucherDiscountType.FreeShip;

    public VoucherDiscountBreakdown Calculate(Entities.Voucher voucher, decimal subtotal, decimal shippingFee)
    {
        if (shippingFee <= 0)
            return new VoucherDiscountBreakdown(0m, 0m);

        var cap = shippingFee;
        if (voucher.DiscountValue > 0)
            cap = Math.Min(cap, Math.Floor(voucher.DiscountValue));
        if (voucher.MaxDiscountAmount.HasValue && voucher.MaxDiscountAmount.Value > 0)
            cap = Math.Min(cap, Math.Floor(voucher.MaxDiscountAmount.Value));

        var shippingDiscount = Math.Clamp(cap, 0m, shippingFee);
        return new VoucherDiscountBreakdown(0m, shippingDiscount);
    }
}

public sealed class VoucherDiscountResolver : IVoucherDiscountResolver
{
    private readonly Dictionary<VoucherDiscountType, IVoucherDiscountStrategy> _strategies;

    public VoucherDiscountResolver(IEnumerable<IVoucherDiscountStrategy> strategies)
    {
        _strategies = strategies.ToDictionary(s => s.DiscountType);
    }

    public IVoucherDiscountStrategy Resolve(VoucherDiscountType discountType)
    {
        if (_strategies.TryGetValue(discountType, out var strategy))
            return strategy;

        throw new NotSupportedException($"Loại khuyến mãi '{discountType}' không được hỗ trợ.");
    }
}
