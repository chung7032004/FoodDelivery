using FoodDelivery.Common;
using FoodDelivery.DTOs.Modifier;
using FoodDelivery.Entities;

namespace FoodDelivery.Service.Interfaces.IModifiers;

/// <summary>
/// Decorator component representing a product with zero or more applied modifiers/toppings.
/// </summary>
public interface IPricedProductItem
{
    decimal UnitPrice { get; }
    decimal? UnitCost { get; }
    string Summary { get; }
    IReadOnlyList<SelectedModifierSnapshotDto> Snapshots { get; }
}

/// <summary>
/// Builds a Decorator chain to compute decorated price, cost, summary, and immutable snapshots.
/// </summary>
public interface IProductPriceCalculator
{
    ResolvedProductModifiersResult Calculate(Product product, IReadOnlyList<ModifierOption> validatedOptions);
    string BuildSignature(IEnumerable<Guid>? optionIds);
}

/// <summary>
/// Context passed through the Chain of Responsibility validation pipeline.
/// </summary>
public sealed class ModifierValidationContext
{
    public ModifierValidationContext(
        Product product,
        IReadOnlyList<ModifierGroup> attachedGroups,
        IReadOnlyList<Guid> requestedOptionIds)
    {
        Product = product;
        AttachedGroups = attachedGroups;
        RequestedOptionIds = requestedOptionIds;
    }

    public Product Product { get; }
    public IReadOnlyList<ModifierGroup> AttachedGroups { get; }
    public IReadOnlyList<Guid> RequestedOptionIds { get; }
    public List<ModifierOption> ResolvedOptions { get; } = new();
}

/// <summary>
/// Single link in the Chain of Responsibility for modifier validation (SRP + OCP).
/// </summary>
public interface IModifierValidationHandler
{
    int Order { get; }
    void SetNext(IModifierValidationHandler? next);
    Task<Result> HandleAsync(ModifierValidationContext context, CancellationToken ct = default);
}

/// <summary>
/// Executes the ordered Chain of Responsibility validation handlers.
/// </summary>
public interface IModifierValidationChain
{
    Task<Result<IReadOnlyList<ModifierOption>>> ValidateAsync(
        Product product,
        IReadOnlyList<ModifierGroup> attachedGroups,
        IEnumerable<Guid>? requestedOptionIds,
        CancellationToken ct = default);
}

/// <summary>
/// Segregated read/pricing facade for CartService and OrderService (ISP + DIP).
/// </summary>
public interface IProductModifierResolver
{
    Task<Result<ResolvedProductModifiersResult>> ResolveAndPriceAsync(
        Product product,
        IEnumerable<Guid>? selectedOptionIds,
        CancellationToken ct = default);
}

/// <summary>
/// Segregated management service for Restaurant Owner / Staff CRUD of modifier groups and options (ISP).
/// </summary>
public interface IModifierManagementService
{
    Task<Result<List<ModifierGroupDto>>> GetPublicModifiersForProductAsync(Guid productId, CancellationToken ct = default);
    Task<Result<List<ModifierGroupDto>>> GetRestaurantGroupsAsync(Guid userId, CancellationToken ct = default);
    Task<Result<ModifierGroupDto>> CreateGroupAsync(Guid userId, SaveModifierGroupRequest request, CancellationToken ct = default);
    Task<Result<ModifierGroupDto>> UpdateGroupAsync(Guid userId, Guid groupId, SaveModifierGroupRequest request, CancellationToken ct = default);
    Task<Result> DeleteGroupAsync(Guid userId, Guid groupId, CancellationToken ct = default);
    Task<Result<ModifierOptionDto>> ToggleOptionAvailabilityAsync(Guid userId, Guid optionId, CancellationToken ct = default);
    Task<Result<ModifierGroupDto>> AssignProductsAsync(Guid userId, Guid groupId, AssignModifierGroupProductsRequest request, CancellationToken ct = default);
}
