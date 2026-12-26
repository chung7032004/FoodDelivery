namespace FoodDelivery.Entities;

/// <summary>
/// Quỹ nền tảng duy nhất (Singleton System Treasury) cho toàn sàn EatRush.
/// Không gắn với bất kỳ UserId Admin cá nhân nào — mọi Admin đều quản trị chung 1 sổ quỹ này kèm Audit Log.
/// </summary>
public class PlatformWallet
{
    public static readonly Guid SystemWalletId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public const string SystemWalletCode = "PLATFORM_TREASURY";

    public Guid Id { get; set; } = SystemWalletId;
    public string Code { get; set; } = SystemWalletCode;
    public decimal Balance { get; set; }
    public decimal TotalRestaurantCommission { get; set; }
    public decimal TotalShipperCommission { get; set; }
    public decimal TotalPlatformFee { get; set; }
    public decimal TotalVoucherSubsidy { get; set; }
    public decimal TotalWithdrawn { get; set; }

    /// <summary>Tỷ lệ hoa hồng thu từ nhà hàng trên tiền món (mặc định 20% = 0.20).</summary>
    public decimal RestaurantCommissionRate { get; set; } = 0.20m;

    /// <summary>Tỷ lệ chiết khấu thu từ phí ship của tài xế (mặc định 20% = 0.20).</summary>
    public decimal ShipperCommissionRate { get; set; } = 0.20m;

    /// <summary>Phí nền tảng cố định mỗi đơn hàng (VNĐ, mặc định 3.000đ).</summary>
    public decimal PlatformFeePerOrder { get; set; } = 3000m;

    /// <summary>
    /// Hạn mức nợ COD tối đa cho phép trên Ví Shipper (VNĐ, mặc định 200.000đ).
    /// Đặt 0đ = bắt buộc Shipper phải nạp ký quỹ dương trước khi nhận đơn COD.
    /// </summary>
    public decimal ShipperCodCreditLimit { get; set; } = 200_000m;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public Guid? UpdatedByAdminId { get; set; }
    public long RowVersion { get; set; }

    public ICollection<PlatformTransaction> Transactions { get; set; } = new List<PlatformTransaction>();
}
