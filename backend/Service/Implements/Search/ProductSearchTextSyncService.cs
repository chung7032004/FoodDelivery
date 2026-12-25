using FoodDelivery.Data;
using FoodDelivery.Service.Interfaces.ISearch;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Service.Implements.Search;

public sealed class ProductSearchTextSyncService : IProductSearchTextSyncService
{
    private readonly FoodContext _context;
    private readonly IProductSearchTextBuilder _searchTextBuilder;

    public ProductSearchTextSyncService(
        FoodContext context,
        IProductSearchTextBuilder searchTextBuilder)
    {
        _context = context;
        _searchTextBuilder = searchTextBuilder;
    }

    public async Task SyncForCategoryAsync(Guid categoryId, CancellationToken cancellationToken = default)
    {
        var products = await _context.Products
            .Include(p => p.Category)
            .Include(p => p.Restaurant)
            .Where(p => p.CategoryId == categoryId)
            .ToListAsync(cancellationToken);

        if (products.Count == 0)
            return;

        foreach (var product in products)
        {
            product.SearchText = _searchTextBuilder.Build(
                product.Name,
                product.Description,
                product.Category?.Name,
                product.Restaurant?.Name);
        }

        await _context.SaveChangesAsync(cancellationToken);
    }

    public async Task SyncForRestaurantAsync(Guid restaurantId, CancellationToken cancellationToken = default)
    {
        var products = await _context.Products
            .Include(p => p.Category)
            .Include(p => p.Restaurant)
            .Where(p => p.RestaurantId == restaurantId)
            .ToListAsync(cancellationToken);

        if (products.Count == 0)
            return;

        foreach (var product in products)
        {
            product.SearchText = _searchTextBuilder.Build(
                product.Name,
                product.Description,
                product.Category?.Name,
                product.Restaurant?.Name);
        }

        await _context.SaveChangesAsync(cancellationToken);
    }
}
