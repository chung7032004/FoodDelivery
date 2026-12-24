using System.ComponentModel.DataAnnotations;
using FoodDelivery.Entities;

namespace FoodDelivery.DTOs.Modifier;

public sealed class ModifierOptionDto
{
    public Guid Id { get; set; }
    public Guid ModifierGroupId { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal PriceDelta { get; set; }
    public decimal? CostDelta { get; set; }
    public bool IsAvailable { get; set; }
    public int DisplayOrder { get; set; }
}

public sealed class ModifierGroupDto
{
    public Guid Id { get; set; }
    public Guid RestaurantId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public ModifierSelectionType SelectionType { get; set; }
    public bool IsRequired { get; set; }
    public int MinSelect { get; set; }
    public int MaxSelect { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; }
    public List<ModifierOptionDto> Options { get; set; } = new();
    public List<Guid> AssignedProductIds { get; set; } = new();
}

public sealed class UpsertModifierOptionRequest
{
    public Guid? Id { get; set; }

    [Required, MaxLength(120)]
    public string Name { get; set; } = string.Empty;

    [Range(0, 100_000_000)]
    public decimal PriceDelta { get; set; }

    [Range(0, 100_000_000)]
    public decimal? CostDelta { get; set; }

    public bool IsAvailable { get; set; } = true;
    public int DisplayOrder { get; set; }
}

public sealed class SaveModifierGroupRequest
{
    [Required, MaxLength(120)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(300)]
    public string? Description { get; set; }

    public ModifierSelectionType SelectionType { get; set; } = ModifierSelectionType.Single;
    public bool IsRequired { get; set; }
    public int MinSelect { get; set; }
    public int MaxSelect { get; set; } = 1;
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public List<UpsertModifierOptionRequest> Options { get; set; } = new();
}

public sealed class AssignModifierGroupProductsRequest
{
    public List<Guid> ProductIds { get; set; } = new();
}

public sealed class SelectedModifierSnapshotDto
{
    public Guid? ModifierOptionId { get; set; }
    public string GroupName { get; set; } = string.Empty;
    public string OptionName { get; set; } = string.Empty;
    public decimal PriceDelta { get; set; }
    public decimal? CostDelta { get; set; }
}

public sealed record ResolvedProductModifiersResult(
    decimal BasePrice,
    decimal EffectiveUnitPrice,
    decimal? EffectiveUnitCost,
    string ModifierSignature,
    string Summary,
    IReadOnlyList<ModifierOption> SelectedOptions,
    IReadOnlyList<SelectedModifierSnapshotDto> Snapshots);
