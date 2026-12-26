namespace FoodDelivery.Entities;

/// <summary>
/// Snapshot đối soát tài chính 1-1 cho mỗi đơn hàng đã hoàn thành (chống đối soát trùng lặp bằng Unique Index trên OrderId).
/// </summary>
public class OrderSettlement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public string OrderCode { get; set; } = string.Empty;
    public Guid RestaurantId { get; set; }
    public Guid? ShipperId { get; set; }
    public PaymentMethod PaymentMethod { get; set; }

    public decimal OrderSubtotal { get; set; }
    public decimal ShippingFee { get; set; }
    public decimal PlatformFee { get; set; }
    public decimal VoucherDiscountTotal { get; set; }
    public decimal PlatformVoucherSubsidy { get; set; }

    public decimal RestaurantCommissionRate { get; set; }
    public decimal ShipperCommissionRate { get; set; }
    public decimal RestaurantCommissionAmount { get; set; }
    public decimal ShipperCommissionAmount { get; set; }

    public decimal RestaurantNetPayout { get; set; }
    public decimal ShipperNetPayout { get; set; }
    public decimal PlatformNetRevenue { get; set; }
    public decimal ShipperCodDeductionAmount { get; set; }

    public bool PartnerWalletsCredited { get; set; }
    public DateTime SettledAt { get; set; } = DateTime.UtcNow;
    public Guid? SettledByUserId { get; set; }
}
