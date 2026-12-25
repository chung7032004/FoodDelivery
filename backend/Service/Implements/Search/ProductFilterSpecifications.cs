using FoodDelivery.DTOs.Product;
using FoodDelivery.Entities;
using FoodDelivery.Service.Interfaces.ISearch;

namespace FoodDelivery.Service.Implements.Search;

public sealed class CategoryFilterSpecification : IProductFilterSpecification
{
    public IQueryable<Product> Apply(IQueryable<Product> query, ProductSearchCriteria criteria)
        => criteria.CategoryId.HasValue
            ? query.Where(p => p.CategoryId == criteria.CategoryId.Value)
            : query;
}

public sealed class RestaurantFilterSpecification : IProductFilterSpecification
{
    public IQueryable<Product> Apply(IQueryable<Product> query, ProductSearchCriteria criteria)
        => criteria.RestaurantId.HasValue
            ? query.Where(p => p.RestaurantId == criteria.RestaurantId.Value)
            : query;
}

public sealed class PriceRangeFilterSpecification : IProductFilterSpecification
{
    public IQueryable<Product> Apply(IQueryable<Product> query, ProductSearchCriteria criteria)
    {
        if (criteria.MinPrice.HasValue)
            query = query.Where(p => p.Price >= criteria.MinPrice.Value);

        if (criteria.MaxPrice.HasValue)
            query = query.Where(p => p.Price <= criteria.MaxPrice.Value);

        return query;
    }
}

public sealed class AvailabilityFilterSpecification : IProductFilterSpecification
{
    public IQueryable<Product> Apply(IQueryable<Product> query, ProductSearchCriteria criteria)
        => criteria.OnlyAvailable
            ? query.Where(p => p.IsAvailable)
            : query;
}
