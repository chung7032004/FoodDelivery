namespace FoodDelivery.DTOs.Order;
public class CreateOrderResponseDto
{
    public Guid OrderId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public OrderStatus Status { get; set; }
    public decimal Subtotal { get; set; }
    public decimal FoodDiscountAmount { get; set; }
    public decimal ShippingDiscountAmount { get; set; }
    public decimal TotalDiscountAmount => FoodDiscountAmount + ShippingDiscountAmount;
    public string? VoucherCode { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal ShippingFee {get; set;}
    public decimal PlatformFee { get; set; }
    public DateTime EstimatedDeliveryTime {get; set;}
    public string? PaymentUrl { get; set; }
}