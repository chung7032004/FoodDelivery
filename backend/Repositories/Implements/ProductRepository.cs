using System.Linq.Expressions;
using FoodDelivery.DTOs.Modifier;
using FoodDelivery.DTOs.Product;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Repositories.Implementations
{
    public class ProductRepository : IProductRepository
    {
        private readonly FoodContext _context;

        public ProductRepository(FoodContext context)
        {
            _context = context;
        }

        public async Task<(int,List<Product>)> GetAllAsync(Guid? categoryId = null, string? searchQuery = null, int Page = 1, int pageSize = 10, Guid? restaurantId = null)
        {
            var query = _context.Products
                .AsNoTracking()
                .Include(p => p.Category)
                .Include(p => p.Restaurant)
                .Include(p => p.ProductImages)
                .Include(p => p.Reviews.Where(r => !r.IsHidden))
                .Where(p => p.Restaurant != null && p.Restaurant.ApplicationStatus == RestaurantApplicationStatus.Approved)
                .AsQueryable();
            if (categoryId.HasValue)
            {
                query = query.Where(p=>p.CategoryId == categoryId);
            }
            if (restaurantId.HasValue)
            {
                query = query.Where(p => p.RestaurantId == restaurantId);
            }
            if (!string.IsNullOrWhiteSpace(searchQuery))
            {
                var pattern = $"%{searchQuery}%";
                query = query.Where(p=>
                EF.Functions.Like(p.Name, pattern) ||
                (p.Category != null && EF.Functions.Like(p.Category.Name, pattern)));
            }
            var totalCount =await query.CountAsync();
            var items = await query.OrderByDescending(p=>p.CreatedAt).Skip((Page-1)*pageSize).Take(pageSize).ToListAsync();
            return (totalCount,items);
        }

        public async Task<Product?> GetByIdAsync(Guid id)
        {
            return await _context.Products
                .Include(p => p.Category)
                .Include(p => p.ProductImages)
                .FirstOrDefaultAsync(p => p.Id == id);
        }

        public async Task<List<Product>> GetByIdsAsync(IEnumerable<Guid> ids)
        {
            var distinctIds = ids
                .Where(id => id != Guid.Empty)
                .Distinct()
                .ToList();

            if (distinctIds.Count == 0)
            {
                return new List<Product>();
            }

            return await _context.Products
                .AsNoTracking()
                .Include(p => p.Category)
                .Include(p => p.ProductImages)
                .Where(p => distinctIds.Contains(p.Id))
                .ToListAsync();
        }

        public async Task<(bool Exists, decimal? CostPrice)> GetCostPriceAsync(Guid id)
        {
            var result = await _context.Products
                .Where(product => product.Id == id)
                .Select(product => new { product.CostPrice })
                .FirstOrDefaultAsync();
            return result is null ? (false, null) : (true, result.CostPrice);
        }
        public async Task<ProductDetailResponseDto?> GetByIdDetailAsync(Guid id)
        {
             return await _context.Products
                .AsNoTracking()
                .Where(p => p.Id == id && p.Restaurant != null && p.Restaurant.ApplicationStatus == RestaurantApplicationStatus.Approved)
                .Select(p => new ProductDetailResponseDto
                {
                    Id = p.Id,
                    Name = p.Name,
                    Description = p.Description,
                    Price = p.Price,
                    IsAvailable = p.IsAvailable,
                    IsFeatured = p.IsFeatured,
                    DisplayOrder = p.DisplayOrder,
                    CreatedAt = p.CreatedAt,
                    UpdatedAt = p.UpdatedAt,
                    CategoryId = p.CategoryId,
                    CategoryName = p.Category.Name,
                    RestaurantId = p.RestaurantId,
                    RestaurantName = p.Restaurant.Name,
                    Images = p.ProductImages
                        .OrderByDescending(i => i.IsMain)
                        .ThenBy(i => i.DisplayOrder)
                        .Select(i => new ProductImageDto
                        {
                            Id = i.Id,
                            ImageUrl = i.ImageUrl,
                            IsMain = i.IsMain,
                            DisplayOrder = i.DisplayOrder
                        }).ToList(),
                    ReviewCount = p.Reviews.Count(r => !r.IsHidden),
                    AverageRating = p.Reviews.Any(r => !r.IsHidden)
                        ? p.Reviews.Where(r => !r.IsHidden).Average(r => r.Rating)
                        : 0,
                    ModifierGroups = p.ProductModifierGroups
                        .Where(pmg => pmg.ModifierGroup.IsActive)
                        .OrderBy(pmg => pmg.DisplayOrder)
                        .ThenBy(pmg => pmg.ModifierGroup.DisplayOrder)
                        .Select(pmg => new ModifierGroupDto
                        {
                            Id = pmg.ModifierGroup.Id,
                            RestaurantId = pmg.ModifierGroup.RestaurantId,
                            Name = pmg.ModifierGroup.Name,
                            Description = pmg.ModifierGroup.Description,
                            SelectionType = pmg.ModifierGroup.SelectionType,
                            IsRequired = pmg.ModifierGroup.IsRequired,
                            MinSelect = pmg.ModifierGroup.MinSelect,
                            MaxSelect = pmg.ModifierGroup.MaxSelect,
                            DisplayOrder = pmg.ModifierGroup.DisplayOrder,
                            IsActive = pmg.ModifierGroup.IsActive,
                            Options = pmg.ModifierGroup.Options
                                .OrderBy(o => o.DisplayOrder)
                                .ThenBy(o => o.Name)
                                .Select(o => new ModifierOptionDto
                                {
                                    Id = o.Id,
                                    ModifierGroupId = o.ModifierGroupId,
                                    Name = o.Name,
                                    PriceDelta = o.PriceDelta,
                                    CostDelta = null,
                                    IsAvailable = o.IsAvailable,
                                    DisplayOrder = o.DisplayOrder
                                })
                                .ToList()
                        })
                        .ToList()
                })
                .FirstOrDefaultAsync();
        }

        public async Task<List<Product>> GetByCategoryAsync(Guid categoryId)
        {
            return await _context.Products
                .Include(p => p.Category)
                .Where(p => p.CategoryId == categoryId)
                .ToListAsync();
        }

        public async Task AddAsync(Product product)
        {
            await _context.Products.AddAsync(product);
        }

        public Task UpdateAsync(Product product)
        {
            _context.Products.Update(product);
            return Task.CompletedTask;
        }

        public Task DeleteAsync(Product product)
        {
            _context.Products.Remove(product);
            return Task.CompletedTask;
        }

        public async Task AddRangeAsync(IEnumerable<Product> products)
        {
            await _context.Products.AddRangeAsync(products);
        }

        public async Task<Dictionary<Guid, int>> GetCategoryItemCountsAsync(
            Guid restaurantId,
            CancellationToken cancellationToken = default)
        {
            return await _context.Products
                .Where(product => product.RestaurantId == restaurantId)
                .GroupBy(product => product.CategoryId)
                .Select(group => new { CategoryId = group.Key, Count = group.Count() })
                .ToDictionaryAsync(item => item.CategoryId, item => item.Count, cancellationToken);
        }

        public async Task<int> CountAsync(Expression<Func<Product, bool>> predicate)
        {
            return await _context.Products.CountAsync(predicate);
        }
    }
}
