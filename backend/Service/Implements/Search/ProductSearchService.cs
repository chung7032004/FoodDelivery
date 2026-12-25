using FoodDelivery.Common;
using FoodDelivery.Data;
using FoodDelivery.DTOs.Product;
using FoodDelivery.Entities;
using FoodDelivery.Service.Interfaces.ISearch;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Service.Implements.Search;

/// <summary>
/// Điều phối toàn bộ pipeline tìm kiếm Cấp 2 theo SOLID:
/// 1. Chuẩn hóa từ khóa (ISearchTextNormalizer)
/// 2. Áp dụng chuỗi bộ lọc mở rộng (IEnumerable&lt;IProductFilterSpecification&gt;)
/// 3. Áp dụng chiến lược tìm kiếm văn bản theo DB Provider (IProductTextSearchStrategy)
/// 4. Áp dụng chiến lược sắp xếp (IProductSortStrategyResolver)
/// </summary>
public sealed class ProductSearchService : IProductSearchService
{
    private readonly FoodContext _context;
    private readonly ISearchTextNormalizer _normalizer;
    private readonly IEnumerable<IProductFilterSpecification> _filterSpecifications;
    private readonly IEnumerable<IProductTextSearchStrategy> _textSearchStrategies;
    private readonly IProductSortStrategyResolver _sortStrategyResolver;

    public ProductSearchService(
        FoodContext context,
        ISearchTextNormalizer normalizer,
        IEnumerable<IProductFilterSpecification> filterSpecifications,
        IEnumerable<IProductTextSearchStrategy> textSearchStrategies,
        IProductSortStrategyResolver sortStrategyResolver)
    {
        _context = context;
        _normalizer = normalizer;
        _filterSpecifications = filterSpecifications;
        _textSearchStrategies = textSearchStrategies;
        _sortStrategyResolver = sortStrategyResolver;
    }

    public async Task<Result<PagedResponse<ProductResponseDto>>> SearchAsync(
        ProductSearchCriteria rawCriteria,
        CancellationToken cancellationToken = default)
    {
        var criteria = (rawCriteria ?? new ProductSearchCriteria()).Normalize();
        var isPostgreSql = _context.Database.IsNpgsql();
        var textStrategy = ResolveTextStrategy(isPostgreSql);

        var query = BuildBaseApprovedQuery();

        foreach (var spec in _filterSpecifications)
        {
            query = spec.Apply(query, criteria);
        }

        var normalizedQuery = _normalizer.Normalize(criteria.Query);
        var tokens = _normalizer.Tokenize(criteria.Query);
        var hasSearchQuery = !string.IsNullOrEmpty(normalizedQuery);

        if (hasSearchQuery)
        {
            query = textStrategy.ApplyTextFilter(query, normalizedQuery, tokens);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var sortStrategy = _sortStrategyResolver.Resolve(criteria.SortBy, hasSearchQuery);
        query = sortStrategy.Apply(query, normalizedQuery, textStrategy);

        var items = await query
            .Skip((criteria.Page - 1) * criteria.PageSize)
            .Take(criteria.PageSize)
            .Select(p => new ProductResponseDto
            {
                Id = p.Id,
                Name = p.Name,
                Description = p.Description ?? string.Empty,
                Price = p.Price,
                MainImageUrl = p.ProductImages
                    .OrderByDescending(i => i.IsMain)
                    .ThenBy(i => i.DisplayOrder)
                    .Select(i => i.ImageUrl)
                    .FirstOrDefault(),
                IsAvailable = p.IsAvailable,
                IsFeatured = p.IsFeatured,
                DisplayOrder = p.DisplayOrder,
                CreatedAt = p.CreatedAt,
                CategoryId = p.CategoryId,
                CategoryName = p.Category.Name,
                RestaurantId = p.RestaurantId,
                RestaurantName = p.Restaurant.Name,
                ReviewCount = p.Reviews.Count(r => !r.IsHidden),
                AverageRating = p.Reviews.Any(r => !r.IsHidden)
                    ? Math.Round(p.Reviews.Where(r => !r.IsHidden).Average(r => (double)r.Rating), 1)
                    : 0
            })
            .ToListAsync(cancellationToken);

        var meta = new PaginationMeta(
            Page: criteria.Page,
            PageSize: items.Count,
            TotalCount: totalCount,
            TotalPages: (int)Math.Ceiling((double)totalCount / criteria.PageSize));

        return Result<PagedResponse<ProductResponseDto>>.Success(new PagedResponse<ProductResponseDto>(items, meta));
    }

    public async Task<Result<List<ProductSearchSuggestionDto>>> SuggestAsync(
        string? query,
        int limit = 6,
        CancellationToken cancellationToken = default)
    {
        var normalizedQuery = _normalizer.Normalize(query);
        if (string.IsNullOrWhiteSpace(normalizedQuery))
            return Result<List<ProductSearchSuggestionDto>>.Success(new List<ProductSearchSuggestionDto>());

        var clampedLimit = Math.Clamp(limit, 1, 15);
        var isPostgreSql = _context.Database.IsNpgsql();
        var textStrategy = ResolveTextStrategy(isPostgreSql);
        var tokens = _normalizer.Tokenize(query);

        var baseQuery = BuildBaseApprovedQuery();
        baseQuery = textStrategy.ApplyTextFilter(baseQuery, normalizedQuery, tokens);
        baseQuery = textStrategy.ApplyRelevanceOrder(baseQuery, normalizedQuery);

        var suggestions = await baseQuery
            .Take(clampedLimit)
            .Select(p => new ProductSearchSuggestionDto
            {
                Id = p.Id,
                Name = p.Name,
                Price = p.Price,
                MainImageUrl = p.ProductImages
                    .OrderByDescending(i => i.IsMain)
                    .ThenBy(i => i.DisplayOrder)
                    .Select(i => i.ImageUrl)
                    .FirstOrDefault(),
                CategoryName = p.Category.Name,
                RestaurantName = p.Restaurant.Name,
                IsAvailable = p.IsAvailable
            })
            .ToListAsync(cancellationToken);

        return Result<List<ProductSearchSuggestionDto>>.Success(suggestions);
    }

    private IQueryable<Product> BuildBaseApprovedQuery()
    {
        return _context.Products
            .AsNoTracking()
            .Where(p => p.Restaurant != null && p.Restaurant.ApplicationStatus == RestaurantApplicationStatus.Approved);
    }

    private IProductTextSearchStrategy ResolveTextStrategy(bool isPostgreSql)
    {
        return _textSearchStrategies.FirstOrDefault(s => s.CanHandle(isPostgreSql))
            ?? throw new InvalidOperationException("Không tìm thấy chiến lược tìm kiếm sản phẩm phù hợp.");
    }
}
