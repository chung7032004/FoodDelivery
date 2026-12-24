using FoodDelivery.DTOs.Modifier;
using FoodDelivery.Entities;
using FoodDelivery.Service.Interfaces.IModifiers;

namespace FoodDelivery.Service.Implements.Modifiers;

/// <summary>
/// Concrete Component in the Decorator pattern representing the undecorated base product.
/// </summary>
public sealed class BaseProductItem : IPricedProductItem
{
    public BaseProductItem(Product product)
    {
        UnitPrice = product.Price;
        UnitCost = product.CostPrice;
        Summary = product.Name;
    }

    public decimal UnitPrice { get; }
    public decimal? UnitCost { get; }
    public string Summary { get; }
    public IReadOnlyList<SelectedModifierSnapshotDto> Snapshots { get; } = Array.Empty<SelectedModifierSnapshotDto>();
}

/// <summary>
/// Concrete Decorator wrapping an IPricedProductItem to apply a single ModifierOption's
/// price delta, cost delta, display summary, and immutable order snapshot.
/// </summary>
public sealed class ModifierOptionDecorator : IPricedProductItem
{
    private readonly IPricedProductItem _inner;
    private readonly ModifierOption _option;
    private readonly List<SelectedModifierSnapshotDto> _snapshots;

    public ModifierOptionDecorator(IPricedProductItem inner, ModifierOption option)
    {
        _inner = inner;
        _option = option;

        _snapshots = new List<SelectedModifierSnapshotDto>(_inner.Snapshots.Count + 1);
        _snapshots.AddRange(_inner.Snapshots);
        _snapshots.Add(new SelectedModifierSnapshotDto
        {
            ModifierOptionId = option.Id,
            GroupName = option.ModifierGroup?.Name ?? string.Empty,
            OptionName = option.Name,
            PriceDelta = option.PriceDelta,
            CostDelta = option.CostDelta
        });
    }

    public decimal UnitPrice => Math.Max(0m, _inner.UnitPrice + _option.PriceDelta);

    public decimal? UnitCost => (_inner.UnitCost, _option.CostDelta) switch
    {
        (null, null) => null,
        (var baseCost, var delta) => Math.Max(0m, (baseCost ?? 0m) + (delta ?? 0m))
    };

    public string Summary => _inner.Snapshots.Count == 0
        ? $"{_inner.Summary} ({_option.Name})"
        : $"{_inner.Summary[..^1]}, {_option.Name})";

    public IReadOnlyList<SelectedModifierSnapshotDto> Snapshots => _snapshots;
}

public sealed class ProductPriceCalculator : IProductPriceCalculator
{
    public ResolvedProductModifiersResult Calculate(Product product, IReadOnlyList<ModifierOption> validatedOptions)
    {
        IPricedProductItem priced = new BaseProductItem(product);
        foreach (var option in validatedOptions)
        {
            priced = new ModifierOptionDecorator(priced, option);
        }

        return new ResolvedProductModifiersResult(
            BasePrice: product.Price,
            EffectiveUnitPrice: priced.UnitPrice,
            EffectiveUnitCost: priced.UnitCost,
            ModifierSignature: BuildSignature(validatedOptions.Select(o => o.Id)),
            Summary: priced.Summary,
            SelectedOptions: validatedOptions,
            Snapshots: priced.Snapshots);
    }

    public string BuildSignature(IEnumerable<Guid>? optionIds)
    {
        if (optionIds is null)
            return string.Empty;

        var sorted = optionIds
            .Where(id => id != Guid.Empty)
            .Distinct()
            .OrderBy(id => id)
            .Select(id => id.ToString("N"));

        return string.Join(",", sorted);
    }
}
