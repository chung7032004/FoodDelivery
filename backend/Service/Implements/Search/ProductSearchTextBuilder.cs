using FoodDelivery.Service.Interfaces.ISearch;

namespace FoodDelivery.Service.Implements.Search;

public sealed class ProductSearchTextBuilder : IProductSearchTextBuilder
{
    private const int MaxSearchTextLength = 1200;
    private readonly ISearchTextNormalizer _normalizer;

    public ProductSearchTextBuilder(ISearchTextNormalizer normalizer)
    {
        _normalizer = normalizer;
    }

    public string Build(string productName, string? description, string? categoryName, string? restaurantName)
    {
        var parts = new[]
        {
            _normalizer.Normalize(productName),
            _normalizer.Normalize(categoryName),
            _normalizer.Normalize(restaurantName),
            _normalizer.Normalize(description)
        }
        .Where(part => !string.IsNullOrWhiteSpace(part));

        var combined = string.Join(' ', parts);
        return combined.Length <= MaxSearchTextLength
            ? combined
            : combined[..MaxSearchTextLength].TrimEnd();
    }
}
