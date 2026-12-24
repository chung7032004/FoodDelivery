using FoodDelivery.Entities;

namespace FoodDelivery.Repositories.Interfaces;

public interface IModifierRepository
{
    Task<List<ModifierGroup>> GetByRestaurantIdAsync(Guid restaurantId, CancellationToken ct = default);
    Task<ModifierGroup?> GetGroupByIdAsync(Guid groupId, CancellationToken ct = default);
    Task<ModifierOption?> GetOptionByIdAsync(Guid optionId, CancellationToken ct = default);
    Task<List<ModifierGroup>> GetActiveGroupsForProductAsync(Guid productId, CancellationToken ct = default);
    Task<Dictionary<Guid, List<ModifierGroup>>> GetActiveGroupsForProductsAsync(IEnumerable<Guid> productIds, CancellationToken ct = default);
    Task AddGroupAsync(ModifierGroup group, CancellationToken ct = default);
    Task RemoveGroupAsync(ModifierGroup group, CancellationToken ct = default);
    Task ReplaceGroupProductAssignmentsAsync(Guid groupId, IReadOnlyCollection<Guid> productIds, CancellationToken ct = default);
}
