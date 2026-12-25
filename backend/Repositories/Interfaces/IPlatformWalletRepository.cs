using FoodDelivery.Entities;

namespace FoodDelivery.Repositories.Interfaces;

public interface IPlatformWalletRepository
{
    Task<PlatformWallet> GetOrCreateTreasuryAsync(CancellationToken cancellationToken = default);
    Task<bool> HasSettlementForOrderAsync(Guid orderId, CancellationToken cancellationToken = default);
    Task<OrderSettlement?> GetSettlementByOrderIdAsync(Guid orderId, CancellationToken cancellationToken = default);
    Task AddSettlementAsync(OrderSettlement settlement, CancellationToken cancellationToken = default);
    Task AddTransactionAsync(PlatformTransaction transaction, CancellationToken cancellationToken = default);
    Task<(int TotalCount, List<PlatformTransaction> Items)> GetTransactionsAsync(
        Guid platformWalletId,
        int page,
        int pageSize,
        PlatformTransactionType? type = null,
        CancellationToken cancellationToken = default);
    Task<(int TotalCount, List<OrderSettlement> Items)> GetSettlementsAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);
    Task<(int Count, decimal TotalGmv, decimal TotalRestaurantPayout, decimal TotalShipperPayout, decimal TotalPlatformNet)> GetSettlementAggregatesAsync(
        CancellationToken cancellationToken = default);
    Task<int> CountUnsettledCompletedOrdersAsync(CancellationToken cancellationToken = default);
    Task<List<Guid>> GetUnsettledCompletedOrderIdsAsync(CancellationToken cancellationToken = default);
}
