namespace FoodDelivery.Entities;

public class ModifierOption
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ModifierGroupId { get; set; }
    public virtual ModifierGroup ModifierGroup { get; set; } = null!;
    public string Name { get; set; } = string.Empty;
    public decimal PriceDelta { get; set; }
    public decimal? CostDelta { get; set; }
    public bool IsAvailable { get; set; } = true;
    public int DisplayOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}
