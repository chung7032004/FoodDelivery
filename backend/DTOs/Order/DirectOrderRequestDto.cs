using FoodDelivery.Constants;

namespace FoodDelivery.DTOs.Order;

public class DirectOrderItemRequestDto
{
    public Guid ProductId { get; set; }
    public int Quantity { get; set; }
    public List<Guid>? ModifierOptionIds { get; set; }
}

public class DirectOrderRequestDto
{
    public List<DirectOrderItemRequestDto> Items { get; set; } = new();
    public Guid AddressId { get; set; }
    public string ShippingService { get; set; } = "Standard";
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.Cash;
    public string? VoucherCode { get; set; }
    public string? Note { get; set; } = string.Empty;
}
