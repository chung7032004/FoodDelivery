using FoodDelivery.Common;
using FoodDelivery.Entities;
using FoodDelivery.Service.Interfaces.IModifiers;

namespace FoodDelivery.Service.Implements.Modifiers;

public abstract class ModifierValidationHandlerBase : IModifierValidationHandler
{
    private IModifierValidationHandler? _next;

    public abstract int Order { get; }

    public void SetNext(IModifierValidationHandler? next) => _next = next;

    public abstract Task<Result> HandleAsync(ModifierValidationContext context, CancellationToken ct = default);

    protected Task<Result> NextAsync(ModifierValidationContext context, CancellationToken ct = default)
    {
        return _next is null ? Task.FromResult(Result.Success()) : _next.HandleAsync(context, ct);
    }
}

/// <summary>
/// Link 1 (SRP): Rejects empty or duplicate modifier option IDs in the same item request.
/// </summary>
public sealed class DuplicateOptionCheckHandler : ModifierValidationHandlerBase
{
    public override int Order => 10;

    public override Task<Result> HandleAsync(ModifierValidationContext context, CancellationToken ct = default)
    {
        if (context.RequestedOptionIds.Any(id => id == Guid.Empty))
        {
            return Task.FromResult(HttpErrors.BadRequest(
                "MODIFIER_OPTION_INVALID",
                "Mã tùy chọn món không hợp lệ."));
        }

        if (context.RequestedOptionIds.Count != context.RequestedOptionIds.Distinct().Count())
        {
            return Task.FromResult(HttpErrors.BadRequest(
                "DUPLICATE_MODIFIER_OPTION",
                "Không thể chọn trùng lặp cùng một tùy chọn trong một món."));
        }

        return NextAsync(context, ct);
    }
}

/// <summary>
/// Link 2 (SRP): Verifies every requested option belongs to an active ModifierGroup attached to this product.
/// </summary>
public sealed class OptionBelongsToProductHandler : ModifierValidationHandlerBase
{
    public override int Order => 20;

    public override Task<Result> HandleAsync(ModifierValidationContext context, CancellationToken ct = default)
    {
        var optionLookup = context.AttachedGroups
            .SelectMany(g => g.Options.Select(o => new { Group = g, Option = o }))
            .ToDictionary(x => x.Option.Id, x => x);

        foreach (var optionId in context.RequestedOptionIds)
        {
            if (!optionLookup.TryGetValue(optionId, out var entry))
            {
                return Task.FromResult(HttpErrors.BadRequest(
                    "MODIFIER_OPTION_INVALID",
                    $"Tùy chọn không thuộc món '{context.Product.Name}'."));
            }

            // Ensure navigation reference is populated for downstream handlers and snapshot builders.
            entry.Option.ModifierGroup ??= entry.Group;
            context.ResolvedOptions.Add(entry.Option);
        }

        return NextAsync(context, ct);
    }
}

/// <summary>
/// Link 3 (SRP): Rejects any selected modifier option that is currently toggled unavailable/out-of-stock.
/// </summary>
public sealed class OptionAvailabilityHandler : ModifierValidationHandlerBase
{
    public override int Order => 30;

    public override Task<Result> HandleAsync(ModifierValidationContext context, CancellationToken ct = default)
    {
        var unavailable = context.ResolvedOptions.FirstOrDefault(o => !o.IsAvailable);
        if (unavailable is not null)
        {
            return Task.FromResult(HttpErrors.BadRequest(
                "MODIFIER_OPTION_UNAVAILABLE",
                $"Tùy chọn '{unavailable.Name}' hiện đang tạm hết."));
        }

        return NextAsync(context, ct);
    }
}

/// <summary>
/// Link 4 (SRP): Enforces IsRequired, Single/Multiple selection type, MinSelect, and MaxSelect per group.
/// </summary>
public sealed class GroupSelectionBoundsHandler : ModifierValidationHandlerBase
{
    public override int Order => 40;

    public override Task<Result> HandleAsync(ModifierValidationContext context, CancellationToken ct = default)
    {
        var selectedByGroup = context.ResolvedOptions
            .GroupBy(o => o.ModifierGroupId)
            .ToDictionary(g => g.Key, g => g.Count());

        foreach (var group in context.AttachedGroups)
        {
            var count = selectedByGroup.GetValueOrDefault(group.Id, 0);
            var effectiveMin = group.IsRequired ? Math.Max(1, group.MinSelect) : Math.Max(0, group.MinSelect);
            var effectiveMax = group.SelectionType == ModifierSelectionType.Single
                ? 1
                : Math.Max(effectiveMin, group.MaxSelect);

            if (count < effectiveMin)
            {
                return Task.FromResult(HttpErrors.BadRequest(
                    "MODIFIER_SELECTION_REQUIRED",
                    $"Vui lòng chọn ít nhất {effectiveMin} mục cho nhóm '{group.Name}' của món '{context.Product.Name}'."));
            }

            if (count > effectiveMax)
            {
                var limitMsg = group.SelectionType == ModifierSelectionType.Single
                    ? $"Nhóm '{group.Name}' chỉ được chọn tối đa 1 mục."
                    : $"Nhóm '{group.Name}' chỉ được chọn tối đa {effectiveMax} mục.";
                return Task.FromResult(HttpErrors.BadRequest("MODIFIER_SELECTION_LIMIT", limitMsg));
            }
        }

        return NextAsync(context, ct);
    }
}

/// <summary>
/// Wires all DI-registered IModifierValidationHandler links in Order sequence (OCP + DIP).
/// </summary>
public sealed class ModifierValidationChain : IModifierValidationChain
{
    private readonly IReadOnlyList<IModifierValidationHandler> _orderedHandlers;

    public ModifierValidationChain(IEnumerable<IModifierValidationHandler> handlers)
    {
        _orderedHandlers = handlers.OrderBy(h => h.Order).ToList();
        for (var i = 0; i < _orderedHandlers.Count; i++)
        {
            _orderedHandlers[i].SetNext(i + 1 < _orderedHandlers.Count ? _orderedHandlers[i + 1] : null);
        }
    }

    public async Task<Result<IReadOnlyList<ModifierOption>>> ValidateAsync(
        Product product,
        IReadOnlyList<ModifierGroup> attachedGroups,
        IEnumerable<Guid>? requestedOptionIds,
        CancellationToken ct = default)
    {
        var optionList = requestedOptionIds?.ToList() ?? new List<Guid>();
        var context = new ModifierValidationContext(product, attachedGroups, optionList);

        if (_orderedHandlers.Count > 0)
        {
            var validation = await _orderedHandlers[0].HandleAsync(context, ct);
            if (!validation.IsSuccess)
            {
                return Result<IReadOnlyList<ModifierOption>>.Failure(
                    validation.ErrorCode ?? "MODIFIER_INVALID",
                    validation.Message ?? "Tùy chọn món không hợp lệ.",
                    validation.StatusCode);
            }
        }

        // Canonical display ordering: group display order -> option display order -> option name
        var groupOrder = attachedGroups
            .Select((g, idx) => new { g.Id, idx })
            .ToDictionary(x => x.Id, x => x.idx);

        var orderedOptions = context.ResolvedOptions
            .OrderBy(o => groupOrder.GetValueOrDefault(o.ModifierGroupId, int.MaxValue))
            .ThenBy(o => o.DisplayOrder)
            .ThenBy(o => o.Name, StringComparer.Ordinal)
            .ToList();

        return Result<IReadOnlyList<ModifierOption>>.Success(orderedOptions);
    }
}
