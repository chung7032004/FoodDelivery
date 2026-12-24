namespace FoodDelivery.Entities;

public class ProductModifierGroup
{
    public Guid ProductId { get; set; }
    public virtual Product Product { get; set; } = null!;
    public Guid ModifierGroupId { get; set; }
    public virtual ModifierGroup ModifierGroup { get; set; } = null!;
    public int DisplayOrder { get; set; }
}
