namespace FoodDelivery.Entities;

public enum WithdrawalRequestStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2
}

/// <summary>
/// Yêu cầu rút tiền từ Ví cá nhân về tài khoản ngân hàng (dành cho Chủ Quán, Shipper và Khách hàng).
/// Số tiền được khấu trừ tạm giữ ngay khi tạo lệnh để chống rút trùng; nếu Admin từ chối sẽ tự động hoàn lại vào Ví.
/// </summary>
public class WithdrawalRequest
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string RequestCode { get; set; } = string.Empty;
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public decimal Amount { get; set; }
    public string BankName { get; set; } = string.Empty;
    public string BankAccountNumber { get; set; } = string.Empty;
    public string BankAccountHolder { get; set; } = string.Empty;
    public WithdrawalRequestStatus Status { get; set; } = WithdrawalRequestStatus.Pending;
    public string? UserNote { get; set; }
    public string? AdminNote { get; set; }
    public string? BankTransferReference { get; set; }
    public Guid? ReviewedByAdminId { get; set; }
    public User? ReviewedByAdmin { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReviewedAt { get; set; }
}
