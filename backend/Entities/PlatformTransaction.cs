namespace FoodDelivery.Entities;

public enum PlatformTransactionType
{
    RestaurantCommission = 0,
    ShipperCommission = 1,
    PlatformFee = 2,
    VoucherSubsidy = 3,
    AdminAdjustment = 4,
    AdminWithdraw = 5
}

public class PlatformTransaction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PlatformWalletId { get; set; }
    public PlatformWallet PlatformWallet { get; set; } = null!;
    public Guid? OrderId { get; set; }
    public Order? Order { get; set; }
    public string? OrderCode { get; set; }
    public PlatformTransactionType Type { get; set; }

    /// <summary>Số tiền biến động (+ là thu vào quỹ sàn, - là chi trợ giá voucher hoặc rút quỹ).</summary>
    public decimal Amount { get; set; }
    public decimal BalanceAfter { get; set; }
    public string Description { get; set; } = string.Empty;
    public Guid? PerformedByAdminId { get; set; }
    public User? PerformedByAdmin { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
