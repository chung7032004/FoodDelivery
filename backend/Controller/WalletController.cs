using FoodDelivery.DTOs.Wallet;
using FoodDelivery.Extensions;
using FoodDelivery.Service.Interfaces;
using FoodDelivery.Service.Interfaces.IFinance;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PermissionConstants = FoodDelivery.Constants.Permissions;

namespace FoodDelivery.Controller;

[ApiController]
[Route("api/wallet")]
[Authorize]
public sealed class WalletController : ControllerBase
{
    private readonly IWalletService _walletService;
    private readonly IWalletTopUpService _walletTopUpService;
    private readonly IWithdrawalService _withdrawalService;
    private readonly IIdempotencyService? _idempotencyService;

    public WalletController(
        IWalletService walletService,
        IWalletTopUpService walletTopUpService,
        IWithdrawalService withdrawalService,
        IIdempotencyService? idempotencyService = null)
    {
        _walletService = walletService;
        _walletTopUpService = walletTopUpService;
        _withdrawalService = withdrawalService;
        _idempotencyService = idempotencyService;
    }

    /// <summary>Gets the authenticated user's wallet balance.</summary>
    [HttpGet]
    [HasPermission(PermissionConstants.Wallet.View)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetBalance(CancellationToken cancellationToken)
    {
        var result = await _walletService.GetBalanceAsync(User.GetUserId(), cancellationToken);
        return Ok(result);
    }

    /// <summary>Gets the authenticated user's paged wallet transaction history.</summary>
    [HttpGet("transactions")]
    [HasPermission(PermissionConstants.Wallet.View)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTransactions(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await _walletService.GetHistoryAsync(
            User.GetUserId(),
            page,
            pageSize,
            cancellationToken);
        return Ok(result);
    }

    /// <summary>Creates a wallet top-up request (VNPay or BankTransfer).</summary>
    [HttpPost("topups")]
    [HasPermission(PermissionConstants.Wallet.View)]
    public async Task<IActionResult> CreateTopUp(
        [FromBody] CreateWalletTopUpRequest request,
        CancellationToken cancellationToken)
        => (await _walletTopUpService.CreateTopUpAsync(User.GetUserId(), request, HttpContext, cancellationToken)).ToActionResult();

    /// <summary>Gets the authenticated user's wallet top-up history.</summary>
    [HttpGet("topups")]
    [HasPermission(PermissionConstants.Wallet.View)]
    public async Task<IActionResult> GetMyTopUps(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
        => (await _walletTopUpService.GetUserTopUpsAsync(User.GetUserId(), page, pageSize, cancellationToken)).ToActionResult();

    /// <summary>Creates a withdrawal request (immediately reserves/debits wallet balance pending Admin transfer).</summary>
    [HttpPost("withdrawals")]
    [HasPermission(PermissionConstants.Wallet.View)]
    public async Task<IActionResult> CreateWithdrawal(
        [FromBody] CreateWithdrawalRequestDto request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey = null,
        CancellationToken cancellationToken = default)
    {
        var userId = User.GetUserId();
        var result = _idempotencyService is not null
            ? await _idempotencyService.ExecuteAsync(
                userId,
                idempotencyKey,
                "POST /api/wallet/withdrawals",
                request,
                () => _withdrawalService.CreateWithdrawalAsync(userId, request, cancellationToken),
                cancellationToken)
            : await _withdrawalService.CreateWithdrawalAsync(userId, request, cancellationToken);
        return result.ToActionResult();
    }

    /// <summary>Gets the authenticated user's withdrawal request history.</summary>
    [HttpGet("withdrawals")]
    [HasPermission(PermissionConstants.Wallet.View)]
    public async Task<IActionResult> GetMyWithdrawals(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken cancellationToken = default)
        => (await _withdrawalService.GetUserWithdrawalsAsync(User.GetUserId(), page, pageSize, cancellationToken)).ToActionResult();
}
