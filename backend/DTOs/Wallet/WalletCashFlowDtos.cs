namespace FoodDelivery.DTOs.Wallet;

public sealed class CreateWalletTopUpRequest
{
    public decimal Amount { get; set; }
    public string Method { get; set; } = "VnPay";
    public string? Note { get; set; }
}

public sealed record WalletTopUpDto(
    Guid Id,
    string ReferenceCode,
    Guid UserId,
    string UserFullName,
    string UserPhone,
    decimal Amount,
    string Method,
    string Status,
    string? Note,
    string? GatewayTransactionNo,
    string? PaymentUrl,
    string? ReviewedByAdminName,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt);

public sealed class ApproveWalletTopUpRequest
{
    public string? GatewayTransactionNo { get; set; }
    public string? Note { get; set; }
}

public sealed class RejectWalletTopUpRequest
{
    public string Reason { get; set; } = string.Empty;
}

public sealed class CreateWithdrawalRequestDto
{
    public decimal Amount { get; set; }
    public string BankName { get; set; } = string.Empty;
    public string BankAccountNumber { get; set; } = string.Empty;
    public string BankAccountHolder { get; set; } = string.Empty;
    public string? UserNote { get; set; }
}

public sealed record WithdrawalRequestDto(
    Guid Id,
    string RequestCode,
    Guid UserId,
    string UserFullName,
    string UserPhone,
    decimal Amount,
    string BankName,
    string BankAccountNumber,
    string BankAccountHolder,
    string Status,
    string? UserNote,
    string? AdminNote,
    string? BankTransferReference,
    string? ReviewedByAdminName,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReviewedAt);

public sealed class ApproveWithdrawalRequestDto
{
    public string BankTransferReference { get; set; } = string.Empty;
    public string? AdminNote { get; set; }
}

public sealed class RejectWithdrawalRequestDto
{
    public string AdminNote { get; set; } = string.Empty;
}
