namespace FoodDelivery.DTOs.Order;
public class OrderHistoryItemResponse
{
    public Guid OrderId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public decimal Subtotal { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal ShippingFee {get; set;}
    public DateTime? EstimatedDeliveryTime {get; set;}
    public OrderStatus CurrentStatus { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    public PaymentStatus PaymentStatus { get; set; }
    public DateTime? PaymentExpiresAt { get; set; }
}