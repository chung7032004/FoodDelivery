using System.ComponentModel.DataAnnotations;

namespace FoodDelivery.DTOs.Review;

public class OrderReviewCreateDto
{
    [Required]
    [MinLength(1, ErrorMessage = "Vui lòng đánh giá ít nhất một món.")]
    public List<ReviewCreateDto> Items { get; set; } = new();
}
