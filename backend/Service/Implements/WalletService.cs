using FoodDelivery.Common;
using FoodDelivery.DTOs.Wallet;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Interfaces;

namespace FoodDelivery.Service.Implements;

public sealed class WalletService : IWalletService
{
    private readonly IWalletRepository _walletRepository;
    private readonly IUnitOfWork _unitOfWork;

    public WalletService(IWalletRepository walletRepository, IUnitOfWork unitOfWork)
    {
        _walletRepository = walletRepository;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<WalletBalanceResponse>> GetBalanceAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var balance = await _walletRepository.GetBalanceAsync(userId, cancellationToken);

        return Result<WalletBalanceResponse>.Success(new WalletBalanceResponse(balance));
    }

    public async Task<Result<PagedResponse<WalletTransactionResponse>>> GetHistoryAsync(
        Guid userId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var walletId = await _walletRepository.GetWalletIdAsync(userId, cancellationToken);
        var (totalCount, records) = await _walletRepository.GetTransactionsAsync(
            walletId,
            page,
            pageSize,
            cancellationToken);
        var transactions = records.Select(transaction => new WalletTransactionResponse(
            transaction.Id,
            transaction.Type.ToString(),
            transaction.Amount,
            transaction.BalanceAfter,
            transaction.OrderId,
            transaction.Description,
            new DateTimeOffset(DateTime.SpecifyKind(transaction.CreatedAt, DateTimeKind.Utc))))
            .ToList();

        return Result<PagedResponse<WalletTransactionResponse>>.Success(new PagedResponse<WalletTransactionResponse>(
            Data: transactions,
            Meta: new PaginationMeta(
                Page: page,
                PageSize: pageSize,
                TotalCount: totalCount,
                TotalPages: (int)Math.Ceiling((double)totalCount / pageSize))));
    }

    public Task CreditAsync(
        Guid userId,
        decimal amount,
        WalletTransactionType type,
        Guid? orderId,
        string description,
        CancellationToken cancellationToken = default) =>
        ChangeBalanceAsync(userId, amount, type, orderId, description, credit: true, allowNegative: false, cancellationToken);

    public Task DebitAsync(
        Guid userId,
        decimal amount,
        WalletTransactionType type,
        Guid? orderId,
        string description,
        CancellationToken cancellationToken = default) =>
        ChangeBalanceAsync(userId, amount, type, orderId, description, credit: false, allowNegative: false, cancellationToken);

    public Task DebitAllowNegativeAsync(
        Guid userId,
        decimal amount,
        WalletTransactionType type,
        Guid? orderId,
        string description,
        CancellationToken cancellationToken = default)
    {
        if (type != WalletTransactionType.CodSettlementDeduction)
            throw new ArgumentException("Only COD settlement deductions may push a wallet balance negative.", nameof(type));

        return ChangeBalanceAsync(userId, amount, type, orderId, description, credit: false, allowNegative: true, cancellationToken);
    }

    private async Task ChangeBalanceAsync(
        Guid userId,
        decimal amount,
        WalletTransactionType type,
        Guid? orderId,
        string description,
        bool credit,
        bool allowNegative,
        CancellationToken cancellationToken)
    {
        if (amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount), "Transaction amount must be greater than zero.");
        if (string.IsNullOrWhiteSpace(description))
            throw new ArgumentException("A transaction description is required.", nameof(description));
        if (type == WalletTransactionType.OrderRefund && orderId is null)
            throw new ArgumentException("Order refunds must reference an order.", nameof(orderId));
        if (credit != (type is WalletTransactionType.OrderRefund
            or WalletTransactionType.TopUp
            or WalletTransactionType.RestaurantPayout
            or WalletTransactionType.ShipperPayout
            or WalletTransactionType.CodDebtRepayment
            or WalletTransactionType.WithdrawalRefund))
            throw new ArgumentException("Transaction type does not match the wallet balance direction.", nameof(type));

        await using var transaction = await _unitOfWork.BeginTransactionIfNotExistsAsync(cancellationToken);

        if (type == WalletTransactionType.OrderRefund
            && await _walletRepository.HasOrderRefundAsync(orderId!.Value, cancellationToken))
        {
            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);
            return;
        }

        var wallet = await _walletRepository.GetByUserIdAsync(userId, cancellationToken);

        if (wallet is null)
        {
            wallet = new Wallet { UserId = userId, Balance = 0m, RowVersion = 0 };
            await _walletRepository.AddAsync(wallet, cancellationToken);
        }

        if (!credit && !allowNegative && wallet.Balance < amount)
            throw new AppException("INSUFFICIENT_WALLET_BALANCE", "Số dư ví không đủ.", 409);

        wallet.Balance = credit ? wallet.Balance + amount : wallet.Balance - amount;
        wallet.RowVersion++;
        await _walletRepository.AddTransactionAsync(new WalletTransaction
        {
            Wallet = wallet,
            Type = type,
            Amount = amount,
            BalanceAfter = wallet.Balance,
            OrderId = orderId,
            Description = description.Trim(),
            CreatedAt = DateTime.UtcNow
        }, cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);
    }
}
