using System.ComponentModel.DataAnnotations;

namespace FoodDelivery.DTOs.Voucher;

public class CreateVoucherDto
{
    [Required]
    [MaxLength(50)]
    public string Code { get; set; } = string.Empty;

    [Required]
    [MaxLength(150)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? Description { get; set; }

    public VoucherDiscountType DiscountType { get; set; } = VoucherDiscountType.FixedAmount;

    public decimal DiscountValue { get; set; }

    public decimal? MaxDiscountAmount { get; set; }

    public decimal MinOrderAmount { get; set; }

    public bool FirstOrderOnly { get; set; }

    public DateTime StartAt { get; set; }

    public DateTime EndAt { get; set; }

    public int? UsageLimit { get; set; }

    public int UsageLimitPerUser { get; set; } = 1;

    public bool IsActive { get; set; } = true;
}

public class UpdateVoucherDto
{
    [Required]
    [MaxLength(150)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? Description { get; set; }

    public VoucherDiscountType DiscountType { get; set; } = VoucherDiscountType.FixedAmount;

    public decimal DiscountValue { get; set; }

    public decimal? MaxDiscountAmount { get; set; }

    public decimal MinOrderAmount { get; set; }

    public bool FirstOrderOnly { get; set; }

    public DateTime StartAt { get; set; }

    public DateTime EndAt { get; set; }

    public int? UsageLimit { get; set; }

    public int UsageLimitPerUser { get; set; } = 1;

    public bool IsActive { get; set; } = true;
}

public class VoucherResponseDto
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public VoucherScope Scope { get; set; }
    public Guid? RestaurantId { get; set; }
    public string? RestaurantName { get; set; }
    public VoucherDiscountType DiscountType { get; set; }
    public decimal DiscountValue { get; set; }
    public decimal? MaxDiscountAmount { get; set; }
    public decimal MinOrderAmount { get; set; }
    public bool FirstOrderOnly { get; set; }
    public DateTime StartAt { get; set; }
    public DateTime EndAt { get; set; }
    public int? UsageLimit { get; set; }
    public int UsedCount { get; set; }
    public int UsageLimitPerUser { get; set; }
    public bool IsActive { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public class AvailableVoucherDto : VoucherResponseDto
{
    public bool IsEligible { get; set; }
    public string? IneligibleReason { get; set; }
    public decimal EstimatedFoodDiscount { get; set; }
    public decimal EstimatedShippingDiscount { get; set; }
    public decimal EstimatedTotalDiscount { get; set; }
    public int UserUsedCount { get; set; }
}

public class VoucherPreviewRequestDto
{
    [Required]
    public string Code { get; set; } = string.Empty;
    public Guid RestaurantId { get; set; }
    public decimal Subtotal { get; set; }
    public decimal ShippingFee { get; set; }
}

public class VoucherPreviewResponseDto
{
    public Guid VoucherId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public VoucherScope Scope { get; set; }
    public VoucherDiscountType DiscountType { get; set; }
    public decimal FoodDiscountAmount { get; set; }
    public decimal ShippingDiscountAmount { get; set; }
    public decimal TotalDiscountAmount { get; set; }
    public decimal FinalTotalAmount { get; set; }
}

public record AppliedVoucherResult(
    Guid VoucherId,
    string VoucherCode,
    decimal FoodDiscountAmount,
    decimal ShippingDiscountAmount);
