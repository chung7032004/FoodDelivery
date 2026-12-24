using FoodDelivery.DTOs.Modifier;

namespace FoodDelivery.DTOs.Cart;
public class CartItemDto
{
    public Guid Id {get; set;}
    public Guid ProductId {get; set;} 
    public int Quantity {get; set;}
    public Guid CategoryId { get; set; }
    public string CategoryName {get; set;} = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public decimal BasePrice { get; set; }
    public decimal Price { get; set; }
    public string ModifierSignature { get; set; } = string.Empty;
    public List<SelectedModifierSnapshotDto> Modifiers { get; set; } = new();
    public string? ImageUrl { get; set; }
    public Guid RestaurantId { get; set; }
    public DateTime AddedAt {get; set;}
    public DateTime UpdatedAt {get; set;}
}