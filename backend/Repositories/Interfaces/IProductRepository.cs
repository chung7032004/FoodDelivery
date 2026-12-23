using System.Linq.Expressions;
using FoodDelivery.DTOs.Product;
using FoodDelivery.Entities;
namespace FoodDelivery.Repositories.Interfaces;
public interface IProductRepository
{
    Task<Product?> GetByIdAsync(Guid id);
    Task<List<Product>> GetByIdsAsync(IEnumerable<Guid> ids);
    Task<(bool Exists, decimal? CostPrice)> GetCostPriceAsync(Guid id);
    Task<ProductDetailResponseDto?> GetByIdDetailAsync(Guid id);
    Task<(int,List<Product>)> GetAllAsync(Guid? categoryId = null, string? searchQuery = null, int Page = 1, int pageSize = 10, Guid? restaurantId = null);
    Task<List<Product>> GetByCategoryAsync(Guid categoryId);
    Task AddAsync(Product product);
    Task UpdateAsync(Product product);
    Task DeleteAsync(Product product);
    Task AddRangeAsync(IEnumerable<Product> products);
    Task<Dictionary<Guid, int>> GetCategoryItemCountsAsync(Guid restaurantId, CancellationToken cancellationToken = default);
    Task<int> CountAsync(Expression<Func<Product, bool>> predicate);
}
