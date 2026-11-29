using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Repositories.Implements;

public sealed class WalletRepository : IWalletRepository
{
    private readonly FoodContext _context;

    public WalletRepository(FoodContext context)
    {
        _context = context;
    }

    public async Task<decimal> GetBalanceAsync(Guid userId, CancellationToken cancellationToken = default) =>
        await _context.Wallets
            .AsNoTracking()
            .Where(wallet => wallet.UserId == userId)
            .Select(wallet => (decimal?)wallet.Balance)
            .SingleOrDefaultAsync(cancellationToken) ?? 0m;

    public Task<Guid?> GetWalletIdAsync(Guid userId, CancellationToken cancellationToken = default) =>
        _context.Wallets
            .AsNoTracking()
            .Where(wallet => wallet.UserId == userId)
            .Select(wallet => (Guid?)wallet.Id)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<(int TotalCount, List<WalletTransaction> Transactions)> GetTransactionsAsync(
        Guid? walletId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        if (!walletId.HasValue)
            return (0, new List<WalletTransaction>());

        var query = _context.WalletTransactions
            .AsNoTracking()
            .Where(transaction => transaction.WalletId == walletId.Value);
        var totalCount = await query.CountAsync(cancellationToken);
        var transactions = await query
            .OrderByDescending(transaction => transaction.CreatedAt)
            .ThenByDescending(transaction => transaction.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        return (totalCount, transactions);
    }

    public Task<bool> HasOrderRefundAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        _context.WalletTransactions.AnyAsync(
            transaction => transaction.OrderId == orderId
                && transaction.Type == WalletTransactionType.OrderRefund,
            cancellationToken);

    public Task<Wallet?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default) =>
        _context.Wallets.SingleOrDefaultAsync(wallet => wallet.UserId == userId, cancellationToken);

    public Task AddAsync(Wallet wallet, CancellationToken cancellationToken = default) =>
        _context.Wallets.AddAsync(wallet, cancellationToken).AsTask();

    public Task AddTransactionAsync(
        WalletTransaction transaction,
        CancellationToken cancellationToken = default) =>
        _context.WalletTransactions.AddAsync(transaction, cancellationToken).AsTask();
}
