namespace FoodDelivery.Entities;

public class CartItemModifier
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CartItemId { get; set; }
    public virtual CartItem CartItem { get; set; } = null!;
    public Guid ModifierOptionId { get; set; }
    public virtual ModifierOption ModifierOption { get; set; } = null!;
}
