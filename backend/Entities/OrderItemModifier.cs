namespace FoodDelivery.Entities;

/// <summary>
/// Immutable snapshot of a selected product modifier/topping at order placement time.
/// </summary>
public class OrderItemModifier
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderItemId { get; set; }
    public virtual OrderItem OrderItem { get; set; } = null!;
    public Guid? ModifierOptionId { get; set; }
    public string GroupNameSnapshot { get; set; } = string.Empty;
    public string OptionNameSnapshot { get; set; } = string.Empty;
    public decimal PriceDeltaSnapshot { get; set; }
    public decimal? CostDeltaSnapshot { get; set; }
}
