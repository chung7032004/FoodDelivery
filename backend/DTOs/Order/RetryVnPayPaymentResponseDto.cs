namespace FoodDelivery.DTOs.Order;

public class RetryVnPayPaymentResponseDto
{
    public Guid OrderId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public string PaymentUrl { get; set; } = string.Empty;
    public DateTime PaymentExpiresAt { get; set; }
}
