using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Repositories.Implements;

public sealed class PlatformWalletRepository : IPlatformWalletRepository
{
    private readonly FoodContext _context;

    public PlatformWalletRepository(FoodContext context)
    {
        _context = context;
    }

    public async Task<PlatformWallet> GetOrCreateTreasuryAsync(CancellationToken cancellationToken = default)
    {
        var wallet = await _context.PlatformWallets
            .SingleOrDefaultAsync(w => w.Code == PlatformWallet.SystemWalletCode, cancellationToken);

        if (wallet is not null)
            return wallet;

        wallet = new PlatformWallet
        {
            Id = PlatformWallet.SystemWalletId,
            Code = PlatformWallet.SystemWalletCode,
            Balance = 0m,
            RestaurantCommissionRate = 0.20m,
            ShipperCommissionRate = 0.20m,
            PlatformFeePerOrder = 3000m,
            UpdatedAt = DateTime.UtcNow,
            RowVersion = 0
        };

        await _context.PlatformWallets.AddAsync(wallet, cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        return wallet;
    }

    public Task<bool> HasSettlementForOrderAsync(Guid orderId, CancellationToken cancellationToken = default)
        => _context.OrderSettlements.AsNoTracking().AnyAsync(s => s.OrderId == orderId, cancellationToken);

    public Task<OrderSettlement?> GetSettlementByOrderIdAsync(Guid orderId, CancellationToken cancellationToken = default)
        => _context.OrderSettlements
            .AsNoTracking()
            .Include(s => s.Order)
                .ThenInclude(o => o.Restaurant)
            .FirstOrDefaultAsync(s => s.OrderId == orderId, cancellationToken);

    public async Task AddSettlementAsync(OrderSettlement settlement, CancellationToken cancellationToken = default)
        => await _context.OrderSettlements.AddAsync(settlement, cancellationToken);

    public async Task AddTransactionAsync(PlatformTransaction transaction, CancellationToken cancellationToken = default)
        => await _context.PlatformTransactions.AddAsync(transaction, cancellationToken);

    public async Task<(int TotalCount, List<PlatformTransaction> Items)> GetTransactionsAsync(
        Guid platformWalletId,
        int page,
        int pageSize,
        PlatformTransactionType? type = null,
        CancellationToken cancellationToken = default)
    {
        var query = _context.PlatformTransactions
            .AsNoTracking()
            .Include(t => t.PerformedByAdmin)
            .Where(t => t.PlatformWalletId == platformWalletId);

        if (type.HasValue)
            query = query.Where(t => t.Type == type.Value);

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(t => t.CreatedAt)
            .ThenByDescending(t => t.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (totalCount, items);
    }

    public async Task<(int TotalCount, List<OrderSettlement> Items)> GetSettlementsAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = _context.OrderSettlements
            .AsNoTracking()
            .Include(s => s.Order)
                .ThenInclude(o => o.Restaurant);

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(s => s.SettledAt)
            .ThenByDescending(s => s.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (totalCount, items);
    }

    public async Task<(int Count, decimal TotalGmv, decimal TotalRestaurantPayout, decimal TotalShipperPayout, decimal TotalPlatformNet)> GetSettlementAggregatesAsync(
        CancellationToken cancellationToken = default)
    {
        var rows = await _context.OrderSettlements
            .AsNoTracking()
            .Select(s => new
            {
                Gmv = s.OrderSubtotal + s.ShippingFee,
                s.RestaurantNetPayout,
                s.ShipperNetPayout,
                s.PlatformNetRevenue
            })
            .ToListAsync(cancellationToken);

        return (
            rows.Count,
            rows.Sum(r => r.Gmv),
            rows.Sum(r => r.RestaurantNetPayout),
            rows.Sum(r => r.ShipperNetPayout),
            rows.Sum(r => r.PlatformNetRevenue));
    }

    public Task<int> CountUnsettledCompletedOrdersAsync(CancellationToken cancellationToken = default)
        => _context.Orders
            .AsNoTracking()
            .Where(o => o.OrderDetail != null
                && o.OrderDetail.Status == OrderStatus.Completed
                && !_context.OrderSettlements.Any(s => s.OrderId == o.Id))
            .CountAsync(cancellationToken);

    public Task<List<Guid>> GetUnsettledCompletedOrderIdsAsync(CancellationToken cancellationToken = default)
        => _context.Orders
            .AsNoTracking()
            .Where(o => o.OrderDetail != null
                && o.OrderDetail.Status == OrderStatus.Completed
                && !_context.OrderSettlements.Any(s => s.OrderId == o.Id))
            .OrderBy(o => o.CreatedAt)
            .Select(o => o.Id)
            .ToListAsync(cancellationToken);
}
