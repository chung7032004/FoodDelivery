namespace FoodDelivery.DTOs.Product;

public static class ProductSortKeys
{
    public const string Relevance = "relevance";
    public const string Popular = "popular";
    public const string PriceAsc = "price_asc";
    public const string PriceDesc = "price_desc";
    public const string Rating = "rating";
    public const string Newest = "newest";
}

public sealed class ProductSearchCriteria
{
    public Guid? CategoryId { get; init; }
    public Guid? RestaurantId { get; init; }
    public string? Query { get; init; }
    public decimal? MinPrice { get; init; }
    public decimal? MaxPrice { get; init; }
    public bool OnlyAvailable { get; init; }
    public string? SortBy { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;

    public ProductSearchCriteria Normalize()
    {
        var normalizedPage = Page < 1 ? 1 : Page;
        var normalizedPageSize = PageSize > 100 ? 100 : PageSize < 1 ? 10 : PageSize;
        var normalizedMin = MinPrice is < 0 ? 0m : MinPrice;
        var normalizedMax = MaxPrice is < 0 ? 0m : MaxPrice;
        if (normalizedMin.HasValue && normalizedMax.HasValue && normalizedMin > normalizedMax)
        {
            (normalizedMin, normalizedMax) = (normalizedMax, normalizedMin);
        }

        return new ProductSearchCriteria
        {
            CategoryId = CategoryId,
            RestaurantId = RestaurantId,
            Query = string.IsNullOrWhiteSpace(Query) ? null : Query.Trim(),
            MinPrice = normalizedMin,
            MaxPrice = normalizedMax,
            OnlyAvailable = OnlyAvailable,
            SortBy = string.IsNullOrWhiteSpace(SortBy) ? null : SortBy.Trim().ToLowerInvariant(),
            Page = normalizedPage,
            PageSize = normalizedPageSize
        };
    }
}

public sealed class ProductSearchSuggestionDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string? MainImageUrl { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public string RestaurantName { get; set; } = string.Empty;
    public bool IsAvailable { get; set; }
}
