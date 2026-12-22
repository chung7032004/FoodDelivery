namespace FoodDelivery.Entities;

public class OrderChatMessage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public OrderChatChannel Channel { get; set; }
    public Guid SenderUserId { get; set; }
    public User SenderUser { get; set; } = null!;
    public string SenderDisplayName { get; set; } = string.Empty;
    public OrderActionBy SenderRole { get; set; }
    public string Content { get; set; } = string.Empty;
    public bool IsSystemMessage { get; set; }
    public DateTime SentAt { get; set; } = DateTime.UtcNow;
}
