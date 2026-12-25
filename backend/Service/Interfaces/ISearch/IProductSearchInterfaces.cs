using FoodDelivery.Common;
using FoodDelivery.DTOs.Product;
using FoodDelivery.Entities;

namespace FoodDelivery.Service.Interfaces.ISearch;

/// <summary>
/// SRP: Chỉ chịu trách nhiệm chuẩn hóa văn bản tìm kiếm tiếng Việt (bỏ dấu, xử lý đ/Đ, chữ thường, lọc ký tự nhiễu).
/// </summary>
public interface ISearchTextNormalizer
{
    string Normalize(string? input);
    IReadOnlyList<string> Tokenize(string? input);
}

/// <summary>
/// SRP: Chỉ chịu trách nhiệm tạo chuỗi SearchText chuẩn hóa từ thông tin món ăn, mô tả, danh mục và nhà hàng.
/// </summary>
public interface IProductSearchTextBuilder
{
    string Build(string productName, string? description, string? categoryName, string? restaurantName);
}

/// <summary>
/// SRP: Giữ SearchText trên bảng Products luôn đồng bộ khi tên danh mục hoặc tên nhà hàng thay đổi.
/// </summary>
public interface IProductSearchTextSyncService
{
    Task SyncForCategoryAsync(Guid categoryId, CancellationToken cancellationToken = default);
    Task SyncForRestaurantAsync(Guid restaurantId, CancellationToken cancellationToken = default);
}

/// <summary>
/// OCP + Specification Pattern: Mỗi bộ lọc độc lập là một class riêng, thêm bộ lọc mới không sửa engine tìm kiếm.
/// </summary>
public interface IProductFilterSpecification
{
    IQueryable<Product> Apply(IQueryable<Product> query, ProductSearchCriteria criteria);
}

/// <summary>
/// OCP + LSP + Strategy Pattern: Chiến lược truy vấn văn bản theo từng loại Database Provider
/// (PostgreSQL Level 2 FTS + pg_trgm vs Fallback cho SQLite/InMemory test).
/// </summary>
public interface IProductTextSearchStrategy
{
    bool CanHandle(bool isPostgreSql);
    IQueryable<Product> ApplyTextFilter(IQueryable<Product> query, string normalizedQuery, IReadOnlyList<string> tokens);
    IQueryable<Product> ApplyRelevanceOrder(IQueryable<Product> query, string normalizedQuery);
}

/// <summary>
/// OCP + Strategy Pattern: Mỗi kiểu sắp xếp là một strategy tách biệt.
/// </summary>
public interface IProductSortStrategy
{
    string SortKey { get; }
    IQueryable<Product> Apply(IQueryable<Product> query, string? normalizedQuery, IProductTextSearchStrategy textStrategy);
}

public interface IProductSortStrategyResolver
{
    IProductSortStrategy Resolve(string? sortKey, bool hasSearchQuery);
}

/// <summary>
/// DIP + ISP: Abstraction tìm kiếm món ăn cấp 2 và gợi ý autocomplete cho Controller/Consumer.
/// </summary>
public interface IProductSearchService
{
    Task<Result<PagedResponse<ProductResponseDto>>> SearchAsync(
        ProductSearchCriteria criteria,
        CancellationToken cancellationToken = default);

    Task<Result<List<ProductSearchSuggestionDto>>> SuggestAsync(
        string? query,
        int limit = 6,
        CancellationToken cancellationToken = default);
}
