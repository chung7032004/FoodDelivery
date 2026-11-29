using FoodDelivery.Entities;

namespace FoodDelivery.Repositories.Interfaces;

public interface IWalletRepository
{
    Task<decimal> GetBalanceAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<Guid?> GetWalletIdAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<(int TotalCount, List<WalletTransaction> Transactions)> GetTransactionsAsync(
        Guid? walletId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);
    Task<bool> HasOrderRefundAsync(Guid orderId, CancellationToken cancellationToken = default);
    Task<Wallet?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);
    Task AddAsync(Wallet wallet, CancellationToken cancellationToken = default);
    Task AddTransactionAsync(WalletTransaction transaction, CancellationToken cancellationToken = default);
}
