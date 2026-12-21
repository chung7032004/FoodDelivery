using System.ComponentModel.DataAnnotations;

namespace FoodDelivery.Entities;

public class OrderDispatchRejection
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid OrderId { get; set; }
    public virtual Order Order { get; set; } = null!;

    public Guid ShipperId { get; set; }
    public virtual Shipper Shipper { get; set; } = null!;

    [MaxLength(300)]
    public string? Reason { get; set; }

    public bool IsTimeout { get; set; }

    public DateTime RejectedAt { get; set; } = DateTime.UtcNow;
}
