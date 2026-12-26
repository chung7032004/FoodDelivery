namespace FoodDelivery.Entities;

public enum WalletTopUpStatus
{
    Pending = 0,
    Completed = 1,
    Failed = 2,
    Cancelled = 3
}

public enum WalletTopUpMethod
{
    VnPay = 0,
    BankTransfer = 1
}

/// <summary>
/// Giao dịch nạp tiền vào Ví cá nhân (Khách hàng nạp đặt món, hoặc Shipper tự nạp ký quỹ / trả nợ COD).
/// </summary>
public class WalletTopUp
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ReferenceCode { get; set; } = string.Empty;
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public decimal Amount { get; set; }
    public WalletTopUpMethod Method { get; set; } = WalletTopUpMethod.VnPay;
    public WalletTopUpStatus Status { get; set; } = WalletTopUpStatus.Pending;
    public string? Note { get; set; }
    public string? GatewayTransactionNo { get; set; }
    public Guid? ReviewedByAdminId { get; set; }
    public User? ReviewedByAdmin { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }
}
