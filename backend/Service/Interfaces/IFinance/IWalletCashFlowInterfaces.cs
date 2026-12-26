using FoodDelivery.Common;
using FoodDelivery.DTOs.Wallet;
using FoodDelivery.Entities;
using Microsoft.AspNetCore.Http;

namespace FoodDelivery.Service.Interfaces.IFinance;

/// <summary>
/// SRP + ISP: Quản lý nạp tiền vào ví cá nhân (VNPay &amp; Chuyển khoản ngân hàng có Admin duyệt).
/// </summary>
public interface IWalletTopUpService
{
    Task<Result<WalletTopUpDto>> CreateTopUpAsync(
        Guid userId,
        CreateWalletTopUpRequest request,
        HttpContext? httpContext,
        CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(Guid topUpId, CancellationToken cancellationToken = default);

    Task<Result<WalletTopUpDto>> ProcessVnPayCallbackAsync(
        Guid topUpId,
        long paidAmountTimes100,
        string? gatewayTransactionNo,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResponse<WalletTopUpDto>>> GetUserTopUpsAsync(
        Guid userId,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResponse<WalletTopUpDto>>> GetAdminTopUpsAsync(
        WalletTopUpStatus? status = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);

    Task<Result<WalletTopUpDto>> ApproveTopUpByAdminAsync(
        Guid adminUserId,
        Guid topUpId,
        ApproveWalletTopUpRequest request,
        CancellationToken cancellationToken = default);

    Task<Result<WalletTopUpDto>> RejectTopUpByAdminAsync(
        Guid adminUserId,
        Guid topUpId,
        RejectWalletTopUpRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// SRP + ISP: Quản lý yêu cầu rút tiền từ Ví về ngân hàng cho Chủ Quán, Shipper và Khách hàng.
/// </summary>
public interface IWithdrawalService
{
    Task<Result<WithdrawalRequestDto>> CreateWithdrawalAsync(
        Guid userId,
        CreateWithdrawalRequestDto request,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResponse<WithdrawalRequestDto>>> GetUserWithdrawalsAsync(
        Guid userId,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default);

    Task<Result<PagedResponse<WithdrawalRequestDto>>> GetAdminWithdrawalsAsync(
        WithdrawalRequestStatus? status = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);

    Task<Result<WithdrawalRequestDto>> ApproveWithdrawalAsync(
        Guid adminUserId,
        Guid withdrawalId,
        ApproveWithdrawalRequestDto request,
        CancellationToken cancellationToken = default);

    Task<Result<WithdrawalRequestDto>> RejectWithdrawalAsync(
        Guid adminUserId,
        Guid withdrawalId,
        RejectWithdrawalRequestDto request,
        CancellationToken cancellationToken = default);
}
