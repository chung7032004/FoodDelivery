using FoodDelivery.DTOs.Finance;
using FoodDelivery.DTOs.Wallet;
using FoodDelivery.Entities;
using FoodDelivery.Extensions;
using FoodDelivery.Service.Interfaces.IFinance;
using Microsoft.AspNetCore.Mvc;
using PermissionConstants = FoodDelivery.Constants.Permissions;

namespace FoodDelivery.Controllers;

[ApiController]
[Route("api/admin/finance")]
[HasPermission(PermissionConstants.Dashboard.ViewSystem)]
public sealed class AdminFinanceController : ControllerBase
{
    private readonly IPlatformFinanceService _financeService;
    private readonly IWalletTopUpService _walletTopUpService;
    private readonly IWithdrawalService _withdrawalService;

    public AdminFinanceController(
        IPlatformFinanceService financeService,
        IWalletTopUpService walletTopUpService,
        IWithdrawalService withdrawalService)
    {
        _financeService = financeService;
        _walletTopUpService = walletTopUpService;
        _withdrawalService = withdrawalService;
    }

    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(CancellationToken cancellationToken)
        => (await _financeService.GetSummaryAsync(cancellationToken)).ToActionResult();

    [HttpGet("transactions")]
    public async Task<IActionResult> GetTransactions(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] PlatformTransactionType? type = null,
        CancellationToken cancellationToken = default)
        => (await _financeService.GetTransactionsAsync(page, pageSize, type, cancellationToken)).ToActionResult();

    [HttpGet("settlements")]
    public async Task<IActionResult> GetSettlements(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
        => (await _financeService.GetSettlementsAsync(page, pageSize, cancellationToken)).ToActionResult();

    [HttpPut("settings")]
    public async Task<IActionResult> UpdateSettings(
        [FromBody] UpdatePlatformFinanceSettingsRequest request,
        CancellationToken cancellationToken)
        => (await _financeService.UpdateSettingsAsync(User.GetUserId(), request, cancellationToken)).ToActionResult();

    [HttpPost("withdraw")]
    public async Task<IActionResult> Withdraw(
        [FromBody] PlatformWalletWithdrawRequest request,
        CancellationToken cancellationToken)
        => (await _financeService.WithdrawAsync(User.GetUserId(), request, cancellationToken)).ToActionResult();

    [HttpPost("backfill-completed")]
    public async Task<IActionResult> BackfillCompletedOrders(CancellationToken cancellationToken)
        => (await _financeService.BackfillCompletedOrdersAsync(User.GetUserId(), cancellationToken)).ToActionResult();

    [HttpGet("shipper-debts")]
    public async Task<IActionResult> GetShipperCodDebts(
        [FromQuery] bool onlyDebtors = false,
        CancellationToken cancellationToken = default)
        => (await _financeService.GetShipperCodDebtsAsync(onlyDebtors, cancellationToken)).ToActionResult();

    [HttpPost("shipper-debts/{shipperId:guid}/settle")]
    public async Task<IActionResult> SettleShipperCodDebt(
        Guid shipperId,
        [FromBody] SettleShipperCodDebtRequest request,
        CancellationToken cancellationToken)
        => (await _financeService.SettleShipperCodDebtAsync(User.GetUserId(), shipperId, request, cancellationToken)).ToActionResult();

    [HttpGet("topups")]
    public async Task<IActionResult> GetTopUps(
        [FromQuery] WalletTopUpStatus? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
        => (await _walletTopUpService.GetAdminTopUpsAsync(status, page, pageSize, cancellationToken)).ToActionResult();

    [HttpPost("topups/{topUpId:guid}/approve")]
    public async Task<IActionResult> ApproveTopUp(
        Guid topUpId,
        [FromBody] ApproveWalletTopUpRequest request,
        CancellationToken cancellationToken)
        => (await _walletTopUpService.ApproveTopUpByAdminAsync(User.GetUserId(), topUpId, request, cancellationToken)).ToActionResult();

    [HttpPost("topups/{topUpId:guid}/reject")]
    public async Task<IActionResult> RejectTopUp(
        Guid topUpId,
        [FromBody] RejectWalletTopUpRequest request,
        CancellationToken cancellationToken)
        => (await _walletTopUpService.RejectTopUpByAdminAsync(User.GetUserId(), topUpId, request, cancellationToken)).ToActionResult();

    [HttpGet("withdrawals")]
    public async Task<IActionResult> GetWithdrawals(
        [FromQuery] WithdrawalRequestStatus? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
        => (await _withdrawalService.GetAdminWithdrawalsAsync(status, page, pageSize, cancellationToken)).ToActionResult();

    [HttpPost("withdrawals/{withdrawalId:guid}/approve")]
    public async Task<IActionResult> ApproveWithdrawal(
        Guid withdrawalId,
        [FromBody] ApproveWithdrawalRequestDto request,
        CancellationToken cancellationToken)
        => (await _withdrawalService.ApproveWithdrawalAsync(User.GetUserId(), withdrawalId, request, cancellationToken)).ToActionResult();

    [HttpPost("withdrawals/{withdrawalId:guid}/reject")]
    public async Task<IActionResult> RejectWithdrawal(
        Guid withdrawalId,
        [FromBody] RejectWithdrawalRequestDto request,
        CancellationToken cancellationToken)
        => (await _withdrawalService.RejectWithdrawalAsync(User.GetUserId(), withdrawalId, request, cancellationToken)).ToActionResult();
}
