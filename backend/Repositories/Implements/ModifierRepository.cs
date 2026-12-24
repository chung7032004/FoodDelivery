using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Repositories.Implements;

public sealed class ModifierRepository : IModifierRepository
{
    private readonly FoodContext _context;

    public ModifierRepository(FoodContext context)
    {
        _context = context;
    }

    public async Task<List<ModifierGroup>> GetByRestaurantIdAsync(Guid restaurantId, CancellationToken ct = default)
    {
        return await _context.ModifierGroups
            .AsNoTracking()
            .Include(g => g.Options.OrderBy(o => o.DisplayOrder).ThenBy(o => o.Name))
            .Include(g => g.ProductModifierGroups)
            .Where(g => g.RestaurantId == restaurantId)
            .OrderBy(g => g.DisplayOrder)
            .ThenBy(g => g.Name)
            .ToListAsync(ct);
    }

    public async Task<ModifierGroup?> GetGroupByIdAsync(Guid groupId, CancellationToken ct = default)
    {
        return await _context.ModifierGroups
            .Include(g => g.Options.OrderBy(o => o.DisplayOrder).ThenBy(o => o.Name))
            .Include(g => g.ProductModifierGroups)
            .FirstOrDefaultAsync(g => g.Id == groupId, ct);
    }

    public async Task<ModifierOption?> GetOptionByIdAsync(Guid optionId, CancellationToken ct = default)
    {
        return await _context.ModifierOptions
            .Include(o => o.ModifierGroup)
            .FirstOrDefaultAsync(o => o.Id == optionId, ct);
    }

    public async Task<List<ModifierGroup>> GetActiveGroupsForProductAsync(Guid productId, CancellationToken ct = default)
    {
        var links = await _context.ProductModifierGroups
            .AsNoTracking()
            .Where(pmg => pmg.ProductId == productId && pmg.ModifierGroup.IsActive)
            .Include(pmg => pmg.ModifierGroup)
                .ThenInclude(g => g.Options.OrderBy(o => o.DisplayOrder).ThenBy(o => o.Name))
            .OrderBy(pmg => pmg.DisplayOrder)
            .ThenBy(pmg => pmg.ModifierGroup.DisplayOrder)
            .ToListAsync(ct);

        return links.Select(pmg => pmg.ModifierGroup).ToList();
    }

    public async Task<Dictionary<Guid, List<ModifierGroup>>> GetActiveGroupsForProductsAsync(
        IEnumerable<Guid> productIds,
        CancellationToken ct = default)
    {
        var distinctIds = productIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (distinctIds.Count == 0)
            return new Dictionary<Guid, List<ModifierGroup>>();

        var links = await _context.ProductModifierGroups
            .AsNoTracking()
            .Where(pmg => distinctIds.Contains(pmg.ProductId) && pmg.ModifierGroup.IsActive)
            .Include(pmg => pmg.ModifierGroup)
                .ThenInclude(g => g.Options.OrderBy(o => o.DisplayOrder).ThenBy(o => o.Name))
            .OrderBy(pmg => pmg.DisplayOrder)
            .ThenBy(pmg => pmg.ModifierGroup.DisplayOrder)
            .ToListAsync(ct);

        return links
            .GroupBy(pmg => pmg.ProductId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(x => x.ModifierGroup).ToList());
    }

    public async Task AddGroupAsync(ModifierGroup group, CancellationToken ct = default)
    {
        await _context.ModifierGroups.AddAsync(group, ct);
    }

    public Task RemoveGroupAsync(ModifierGroup group, CancellationToken ct = default)
    {
        _context.ModifierGroups.Remove(group);
        return Task.CompletedTask;
    }

    public async Task ReplaceGroupProductAssignmentsAsync(
        Guid groupId,
        IReadOnlyCollection<Guid> productIds,
        CancellationToken ct = default)
    {
        var existing = await _context.ProductModifierGroups
            .Where(pmg => pmg.ModifierGroupId == groupId)
            .ToListAsync(ct);

        if (existing.Count > 0)
        {
            _context.ProductModifierGroups.RemoveRange(existing);
        }

        var distinctProductIds = productIds.Where(id => id != Guid.Empty).Distinct().ToList();
        for (var i = 0; i < distinctProductIds.Count; i++)
        {
            await _context.ProductModifierGroups.AddAsync(new ProductModifierGroup
            {
                ProductId = distinctProductIds[i],
                ModifierGroupId = groupId,
                DisplayOrder = i
            }, ct);
        }
    }
}
