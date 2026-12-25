using FoodDelivery.DTOs.Product;
using FoodDelivery.Entities;
using FoodDelivery.Service.Interfaces.ISearch;

namespace FoodDelivery.Service.Implements.Search;

public sealed class RelevanceSortStrategy : IProductSortStrategy
{
    public string SortKey => ProductSortKeys.Relevance;

    public IQueryable<Product> Apply(
        IQueryable<Product> query,
        string? normalizedQuery,
        IProductTextSearchStrategy textStrategy)
        => textStrategy.ApplyRelevanceOrder(query, normalizedQuery ?? string.Empty);
}

public sealed class PopularSortStrategy : IProductSortStrategy
{
    public string SortKey => ProductSortKeys.Popular;

    public IQueryable<Product> Apply(
        IQueryable<Product> query,
        string? normalizedQuery,
        IProductTextSearchStrategy textStrategy)
        => query
            .OrderByDescending(p => p.IsAvailable)
            .ThenByDescending(p => p.IsFeatured)
            .ThenByDescending(p => p.Reviews.Count(r => !r.IsHidden))
            .ThenByDescending(p => p.CreatedAt);
}

public sealed class PriceAscSortStrategy : IProductSortStrategy
{
    public string SortKey => ProductSortKeys.PriceAsc;

    public IQueryable<Product> Apply(
        IQueryable<Product> query,
        string? normalizedQuery,
        IProductTextSearchStrategy textStrategy)
        => query
            .OrderBy(p => (double)p.Price)
            .ThenByDescending(p => p.IsAvailable)
            .ThenByDescending(p => p.CreatedAt);
}

public sealed class PriceDescSortStrategy : IProductSortStrategy
{
    public string SortKey => ProductSortKeys.PriceDesc;

    public IQueryable<Product> Apply(
        IQueryable<Product> query,
        string? normalizedQuery,
        IProductTextSearchStrategy textStrategy)
        => query
            .OrderByDescending(p => (double)p.Price)
            .ThenByDescending(p => p.IsAvailable)
            .ThenByDescending(p => p.CreatedAt);
}

public sealed class RatingSortStrategy : IProductSortStrategy
{
    public string SortKey => ProductSortKeys.Rating;

    public IQueryable<Product> Apply(
        IQueryable<Product> query,
        string? normalizedQuery,
        IProductTextSearchStrategy textStrategy)
        => query
            .OrderByDescending(p => p.Reviews.Any(r => !r.IsHidden)
                ? p.Reviews.Where(r => !r.IsHidden).Average(r => (double)r.Rating)
                : 0d)
            .ThenByDescending(p => p.Reviews.Count(r => !r.IsHidden))
            .ThenByDescending(p => p.CreatedAt);
}

public sealed class NewestSortStrategy : IProductSortStrategy
{
    public string SortKey => ProductSortKeys.Newest;

    public IQueryable<Product> Apply(
        IQueryable<Product> query,
        string? normalizedQuery,
        IProductTextSearchStrategy textStrategy)
        => query.OrderByDescending(p => p.CreatedAt);
}

public sealed class ProductSortStrategyResolver : IProductSortStrategyResolver
{
    private readonly IReadOnlyDictionary<string, IProductSortStrategy> _strategies;

    public ProductSortStrategyResolver(IEnumerable<IProductSortStrategy> strategies)
    {
        _strategies = strategies.ToDictionary(s => s.SortKey, StringComparer.OrdinalIgnoreCase);
    }

    public IProductSortStrategy Resolve(string? sortKey, bool hasSearchQuery)
    {
        var requestedKey = string.IsNullOrWhiteSpace(sortKey)
            ? (hasSearchQuery ? ProductSortKeys.Relevance : ProductSortKeys.Newest)
            : sortKey.Trim().ToLowerInvariant();

        // Tương thích các alias cũ từ Frontend như price-asc / price-desc
        requestedKey = requestedKey switch
        {
            "price-asc" => ProductSortKeys.PriceAsc,
            "price-desc" => ProductSortKeys.PriceDesc,
            _ => requestedKey
        };

        if (_strategies.TryGetValue(requestedKey, out var strategy))
            return strategy;

        return hasSearchQuery && _strategies.TryGetValue(ProductSortKeys.Relevance, out var relevance)
            ? relevance
            : _strategies[ProductSortKeys.Newest];
    }
}
