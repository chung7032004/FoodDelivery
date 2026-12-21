namespace FoodDelivery.Entities;

public class VoucherUsage
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid VoucherId { get; set; }
    public virtual Voucher Voucher { get; set; } = null!;

    public Guid UserId { get; set; }
    public virtual User User { get; set; } = null!;

    public Guid OrderId { get; set; }
    public virtual Order Order { get; set; } = null!;

    public decimal FoodDiscountAmount { get; set; }

    public decimal ShippingDiscountAmount { get; set; }

    public VoucherUsageStatus Status { get; set; } = VoucherUsageStatus.Applied;

    public DateTime UsedAt { get; set; } = DateTime.UtcNow;

    public DateTime? ReleasedAt { get; set; }
}
