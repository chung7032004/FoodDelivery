using FoodDelivery.Entities;
using FoodDelivery.Service.Interfaces.ISearch;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Service.Implements.Search;

/// <summary>
/// Chiến lược tìm kiếm Cấp 2 cho PostgreSQL:
/// Kết hợp ILIKE (hỗ trợ từ khóa ngắn 1-2 ký tự), Full-Text Search (tsvector 'simple')
/// và pg_trgm (TrigramsWordSimilarity chịu lỗi gõ sai chính tả) trên cột SearchText đã đánh GIN Index.
/// </summary>
public sealed class PostgresLevel2SearchStrategy : IProductTextSearchStrategy
{
    private const double MinWordSimilarityThreshold = 0.55;

    public bool CanHandle(bool isPostgreSql) => isPostgreSql;

    public IQueryable<Product> ApplyTextFilter(
        IQueryable<Product> query,
        string normalizedQuery,
        IReadOnlyList<string> tokens)
    {
        if (string.IsNullOrWhiteSpace(normalizedQuery))
            return query;

        var phrasePattern = $"%{normalizedQuery}%";

        if (normalizedQuery.Length < 3)
        {
            return query.Where(p =>
                EF.Functions.ILike(p.SearchText, phrasePattern) ||
                EF.Functions.ILike(p.Name, phrasePattern) ||
                (p.Category != null && EF.Functions.ILike(p.Category.Name, phrasePattern)));
        }

        return query.Where(p =>
            EF.Functions.ILike(p.SearchText, phrasePattern) ||
            EF.Functions.ToTsVector("simple", p.SearchText)
                .Matches(EF.Functions.PlainToTsQuery("simple", normalizedQuery)) ||
            EF.Functions.TrigramsWordSimilarity(normalizedQuery, p.SearchText) >= MinWordSimilarityThreshold);
    }

    public IQueryable<Product> ApplyRelevanceOrder(IQueryable<Product> query, string normalizedQuery)
    {
        if (string.IsNullOrWhiteSpace(normalizedQuery))
        {
            return query
                .OrderByDescending(p => p.IsAvailable)
                .ThenByDescending(p => p.IsFeatured)
                .ThenByDescending(p => p.CreatedAt);
        }

        var phrasePattern = $"%{normalizedQuery}%";
        var prefixPattern = $"{normalizedQuery}%";

        return query
            .OrderByDescending(p => EF.Functions.ILike(p.SearchText, prefixPattern))
            .ThenByDescending(p => EF.Functions.ILike(p.SearchText, phrasePattern))
            .ThenByDescending(p => EF.Functions.TrigramsWordSimilarity(normalizedQuery, p.SearchText))
            .ThenByDescending(p => EF.Functions.ToTsVector("simple", p.SearchText)
                .Rank(EF.Functions.PlainToTsQuery("simple", normalizedQuery)))
            .ThenByDescending(p => p.IsAvailable)
            .ThenByDescending(p => p.IsFeatured)
            .ThenByDescending(p => p.CreatedAt);
    }
}

/// <summary>
/// Chiến lược dự phòng (LSP) cho SQLite in-memory tests hoặc các provider không phải PostgreSQL.
/// Sử dụng tìm kiếm không dấu theo từng token trên cột SearchText hoàn toàn tương thích SQL chuẩn.
/// </summary>
public sealed class FallbackProductSearchStrategy : IProductTextSearchStrategy
{
    public bool CanHandle(bool isPostgreSql) => !isPostgreSql;

    public IQueryable<Product> ApplyTextFilter(
        IQueryable<Product> query,
        string normalizedQuery,
        IReadOnlyList<string> tokens)
    {
        if (string.IsNullOrWhiteSpace(normalizedQuery))
            return query;

        if (tokens.Count <= 1)
        {
            return query.Where(p =>
                p.SearchText.Contains(normalizedQuery) ||
                p.Name.ToLower().Contains(normalizedQuery));
        }

        var filtered = query;
        foreach (var token in tokens)
        {
            var currentToken = token;
            filtered = filtered.Where(p =>
                p.SearchText.Contains(currentToken) ||
                p.Name.ToLower().Contains(currentToken));
        }

        return filtered;
    }

    public IQueryable<Product> ApplyRelevanceOrder(IQueryable<Product> query, string normalizedQuery)
    {
        if (string.IsNullOrWhiteSpace(normalizedQuery))
        {
            return query
                .OrderByDescending(p => p.IsAvailable)
                .ThenByDescending(p => p.IsFeatured)
                .ThenByDescending(p => p.CreatedAt);
        }

        return query
            .OrderByDescending(p => p.SearchText.StartsWith(normalizedQuery))
            .ThenByDescending(p => p.SearchText.Contains(normalizedQuery))
            .ThenByDescending(p => p.IsAvailable)
            .ThenByDescending(p => p.IsFeatured)
            .ThenByDescending(p => p.CreatedAt);
    }
}
