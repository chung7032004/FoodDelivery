using FoodDelivery.Entities;

namespace FoodDelivery.Service.Interfaces.IVoucher;

public record VoucherDiscountBreakdown(decimal FoodDiscount, decimal ShippingDiscount)
{
    public decimal TotalDiscount => FoodDiscount + ShippingDiscount;
}

public interface IVoucherDiscountStrategy
{
    VoucherDiscountType DiscountType { get; }
    VoucherDiscountBreakdown Calculate(Voucher voucher, decimal subtotal, decimal shippingFee);
}

public interface IVoucherDiscountResolver
{
    IVoucherDiscountStrategy Resolve(VoucherDiscountType discountType);
}
