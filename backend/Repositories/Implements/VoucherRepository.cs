using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Repositories.Implements;

public sealed class VoucherRepository : IVoucherRepository
{
    private readonly FoodContext _context;

    public VoucherRepository(FoodContext context)
    {
        _context = context;
    }

    public Task<Voucher?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        _context.Vouchers
            .Include(v => v.Restaurant)
            .FirstOrDefaultAsync(v => v.Id == id, cancellationToken);

    public Task<Voucher?> GetByCodeAsync(string normalizedCode, CancellationToken cancellationToken = default) =>
        _context.Vouchers
            .Include(v => v.Restaurant)
            .FirstOrDefaultAsync(v => v.Code == normalizedCode, cancellationToken);

    public Task<bool> CodeExistsAsync(
        string normalizedCode,
        Guid? excludeId = null,
        CancellationToken cancellationToken = default) =>
        _context.Vouchers.AnyAsync(
            v => v.Code == normalizedCode && (!excludeId.HasValue || v.Id != excludeId.Value),
            cancellationToken);

    public async Task<(List<Voucher> Items, int TotalCount)> GetPagedForAdminAsync(
        string? search,
        VoucherScope? scope,
        VoucherDiscountType? discountType,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = _context.Vouchers
            .AsNoTracking()
            .Include(v => v.Restaurant)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(v =>
                EF.Functions.Like(v.Code, term)
                || EF.Functions.Like(v.Title, term)
                || (v.Restaurant != null && EF.Functions.Like(v.Restaurant.Name, term)));
        }

        if (scope.HasValue)
            query = query.Where(v => v.Scope == scope.Value);
        if (discountType.HasValue)
            query = query.Where(v => v.DiscountType == discountType.Value);
        if (isActive.HasValue)
            query = query.Where(v => v.IsActive == isActive.Value);

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(v => v.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<(List<Voucher> Items, int TotalCount)> GetPagedForRestaurantAsync(
        Guid restaurantId,
        string? search,
        VoucherDiscountType? discountType,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = _context.Vouchers
            .AsNoTracking()
            .Include(v => v.Restaurant)
            .Where(v => v.Scope == VoucherScope.Restaurant && v.RestaurantId == restaurantId);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(v => EF.Functions.Like(v.Code, term) || EF.Functions.Like(v.Title, term));
        }

        if (discountType.HasValue)
            query = query.Where(v => v.DiscountType == discountType.Value);
        if (isActive.HasValue)
            query = query.Where(v => v.IsActive == isActive.Value);

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(v => v.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public Task<List<Voucher>> GetPublicActiveAsync(
        Guid? restaurantId = null,
        VoucherDiscountType? discountType = null,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var query = _context.Vouchers
            .AsNoTracking()
            .Include(v => v.Restaurant)
            .Where(v => v.IsActive
                && v.EndAt >= now
                && (v.UsageLimit == null || v.UsedCount < v.UsageLimit)
                && (v.Scope == VoucherScope.Platform
                    || (v.Restaurant != null && v.Restaurant.ApplicationStatus == RestaurantApplicationStatus.Approved)));

        if (restaurantId.HasValue)
            query = query.Where(v => v.Scope == VoucherScope.Platform || v.RestaurantId == restaurantId.Value);

        if (discountType.HasValue)
            query = query.Where(v => v.DiscountType == discountType.Value);

        return query
            .OrderBy(v => v.Scope)
            .ThenByDescending(v => v.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public Task<List<Voucher>> GetCandidateForCheckoutAsync(
        Guid restaurantId,
        DateTime utcNow,
        CancellationToken cancellationToken = default) =>
        _context.Vouchers
            .AsNoTracking()
            .Include(v => v.Restaurant)
            .Where(v => v.IsActive
                && v.StartAt <= utcNow
                && v.EndAt >= utcNow
                && (v.Scope == VoucherScope.Platform || v.RestaurantId == restaurantId))
            .OrderBy(v => v.Scope)
            .ThenByDescending(v => v.DiscountValue)
            .ToListAsync(cancellationToken);

    public async Task<Dictionary<Guid, int>> GetUserAppliedUsageCountsAsync(
        Guid userId,
        IEnumerable<Guid> voucherIds,
        CancellationToken cancellationToken = default)
    {
        var ids = voucherIds.Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<Guid, int>();

        return await _context.VoucherUsages
            .AsNoTracking()
            .Where(vu => vu.UserId == userId
                && vu.Status == VoucherUsageStatus.Applied
                && ids.Contains(vu.VoucherId))
            .GroupBy(vu => vu.VoucherId)
            .Select(g => new { VoucherId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.VoucherId, x => x.Count, cancellationToken);
    }

    public Task<int> CountUserAppliedUsagesAsync(
        Guid voucherId,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        _context.VoucherUsages.CountAsync(
            vu => vu.VoucherId == voucherId
                && vu.UserId == userId
                && vu.Status == VoucherUsageStatus.Applied,
            cancellationToken);

    public Task<bool> HasUserCompletedOrderAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        _context.Orders.AnyAsync(
            o => o.CustomerId == userId
                && o.OrderDetail != null
                && o.OrderDetail.Status != OrderStatus.Cancelled,
            cancellationToken);

    public Task<int> TryIncrementUsedCountAsync(
        Guid voucherId,
        CancellationToken cancellationToken = default) =>
        _context.Vouchers
            .Where(v => v.Id == voucherId
                && v.IsActive
                && (v.UsageLimit == null || v.UsedCount < v.UsageLimit))
            .ExecuteUpdateAsync(
                updates => updates.SetProperty(v => v.UsedCount, v => v.UsedCount + 1),
                cancellationToken);

    public Task DecrementUsedCountAsync(
        Guid voucherId,
        CancellationToken cancellationToken = default) =>
        _context.Vouchers
            .Where(v => v.Id == voucherId && v.UsedCount > 0)
            .ExecuteUpdateAsync(
                updates => updates.SetProperty(v => v.UsedCount, v => v.UsedCount - 1),
                cancellationToken);

    public async Task AddAsync(Voucher voucher, CancellationToken cancellationToken = default) =>
        await _context.Vouchers.AddAsync(voucher, cancellationToken);

    public Task UpdateAsync(Voucher voucher, CancellationToken cancellationToken = default)
    {
        _context.Vouchers.Update(voucher);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(Voucher voucher, CancellationToken cancellationToken = default)
    {
        _context.Vouchers.Remove(voucher);
        return Task.CompletedTask;
    }

    public async Task AddUsageAsync(VoucherUsage usage, CancellationToken cancellationToken = default) =>
        await _context.VoucherUsages.AddAsync(usage, cancellationToken);

    public Task<VoucherUsage?> GetAppliedUsageByOrderIdAsync(
        Guid orderId,
        CancellationToken cancellationToken = default) =>
        _context.VoucherUsages
            .Include(vu => vu.Voucher)
            .FirstOrDefaultAsync(
                vu => vu.OrderId == orderId && vu.Status == VoucherUsageStatus.Applied,
                cancellationToken);
}
