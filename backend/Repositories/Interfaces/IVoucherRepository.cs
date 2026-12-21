using FoodDelivery.Entities;

namespace FoodDelivery.Repositories.Interfaces;

public interface IVoucherRepository
{
    Task<Voucher?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Voucher?> GetByCodeAsync(string normalizedCode, CancellationToken cancellationToken = default);
    Task<bool> CodeExistsAsync(string normalizedCode, Guid? excludeId = null, CancellationToken cancellationToken = default);

    Task<(List<Voucher> Items, int TotalCount)> GetPagedForAdminAsync(
        string? search,
        VoucherScope? scope,
        VoucherDiscountType? discountType,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<(List<Voucher> Items, int TotalCount)> GetPagedForRestaurantAsync(
        Guid restaurantId,
        string? search,
        VoucherDiscountType? discountType,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<List<Voucher>> GetPublicActiveAsync(
        Guid? restaurantId = null,
        VoucherDiscountType? discountType = null,
        CancellationToken cancellationToken = default);

    Task<List<Voucher>> GetCandidateForCheckoutAsync(
        Guid restaurantId,
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    Task<Dictionary<Guid, int>> GetUserAppliedUsageCountsAsync(
        Guid userId,
        IEnumerable<Guid> voucherIds,
        CancellationToken cancellationToken = default);

    Task<int> CountUserAppliedUsagesAsync(
        Guid voucherId,
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<bool> HasUserCompletedOrderAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task<int> TryIncrementUsedCountAsync(
        Guid voucherId,
        CancellationToken cancellationToken = default);

    Task DecrementUsedCountAsync(
        Guid voucherId,
        CancellationToken cancellationToken = default);

    Task AddAsync(Voucher voucher, CancellationToken cancellationToken = default);
    Task UpdateAsync(Voucher voucher, CancellationToken cancellationToken = default);
    Task DeleteAsync(Voucher voucher, CancellationToken cancellationToken = default);

    Task AddUsageAsync(VoucherUsage usage, CancellationToken cancellationToken = default);
    Task<VoucherUsage?> GetAppliedUsageByOrderIdAsync(Guid orderId, CancellationToken cancellationToken = default);
}
