using FoodDelivery.DTOs.Finance;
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

    public AdminFinanceController(IPlatformFinanceService financeService)
    {
        _financeService = financeService;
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
}
