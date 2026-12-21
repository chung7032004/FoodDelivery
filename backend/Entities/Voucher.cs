using System.ComponentModel.DataAnnotations;

namespace FoodDelivery.Entities;

public class Voucher
{
    public Guid Id { get; set; } = Guid.NewGuid();

    [Required]
    [MaxLength(50)]
    public string Code { get; set; } = string.Empty;

    [Required]
    [MaxLength(150)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? Description { get; set; }

    public VoucherScope Scope { get; set; } = VoucherScope.Platform;

    public Guid? RestaurantId { get; set; }
    public virtual Restaurant? Restaurant { get; set; }

    public VoucherDiscountType DiscountType { get; set; } = VoucherDiscountType.FixedAmount;

    public decimal DiscountValue { get; set; }

    public decimal? MaxDiscountAmount { get; set; }

    public decimal MinOrderAmount { get; set; }

    public bool FirstOrderOnly { get; set; }

    public DateTime StartAt { get; set; }

    public DateTime EndAt { get; set; }

    public int? UsageLimit { get; set; }

    public int UsedCount { get; set; }

    public int UsageLimitPerUser { get; set; } = 1;

    public bool IsActive { get; set; } = true;

    public Guid CreatedByUserId { get; set; }
    public virtual User CreatedByUser { get; set; } = null!;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? UpdatedAt { get; set; }

    public virtual ICollection<VoucherUsage> Usages { get; set; } = new List<VoucherUsage>();
}
