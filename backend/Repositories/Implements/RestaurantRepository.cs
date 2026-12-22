using FoodDelivery.DTOs.Restaurant;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Repositories.Implementations;
public class RestaurantRepository : IRestaurantRepository
{
    private readonly FoodContext _context;
    public RestaurantRepository(FoodContext context)
    {
        _context = context;
    }

    // Lấy quán theo Id
    public async Task<Restaurant?> GetByIdAsync(Guid restaurantId)
    {
        return await _context.Restaurants
            .FirstOrDefaultAsync(r => r.Id == restaurantId);
    }

    public async Task<(double AverageRating, int ReviewCount)> GetReviewSummaryAsync(Guid restaurantId)
    {
        var summary = await _context.Reviews
            .AsNoTracking()
            .Where(review => review.RestaurantId == restaurantId && !review.IsHidden)
            .GroupBy(review => review.RestaurantId)
            .Select(reviews => new
            {
                AverageRating = reviews.Average(review => (double)review.Rating),
                ReviewCount = reviews.Count()
            })
            .SingleOrDefaultAsync();

        return summary is null
            ? (0d, 0)
            : (summary.AverageRating, summary.ReviewCount);
    }

    // Lấy quán mà user đang quản lý (qua bảng Staff)
    public async Task<Restaurant?> GetRestaurantByUserIdAsync(Guid userId)
    {
        return await _context.Restaurants
            .OrderByDescending(r => r.OwnerId == userId)
            .FirstOrDefaultAsync(r => r.OwnerId == userId || r.Staff.Any(staff => staff.UserId == userId && staff.IsActive));
    }

    public async Task<Restaurant?> GetStatusByIdAsync(Guid restaurantId)
    {
        return await _context.Restaurants
            .AsNoTracking()
            .Where(r => r.Id == restaurantId)
            .Select(r => new Restaurant
            {
                Id = r.Id,
                IsOpen = r.IsOpen,
                OpenTime = r.OpenTime,
                CloseTime = r.CloseTime,
                ClosingMessage = r.ClosingMessage,
                UpdatedAt = r.UpdatedAt
            })
            .FirstOrDefaultAsync();
    }

    public Task<bool> IsApprovedAsync(Guid restaurantId, CancellationToken cancellationToken = default) =>
        _context.Restaurants.AnyAsync(
            restaurant => restaurant.Id == restaurantId
                && restaurant.ApplicationStatus == RestaurantApplicationStatus.Approved,
            cancellationToken);

    public async Task<List<Guid>> GetNotificationRecipientIdsAsync(
        Guid restaurantId,
        CancellationToken cancellationToken = default)
    {
        var ownerIds = await _context.Restaurants
            .Where(restaurant => restaurant.Id == restaurantId)
            .Select(restaurant => restaurant.OwnerId)
            .ToListAsync(cancellationToken);
        var staffIds = await _context.Staff
            .Where(staff => staff.IsActive && staff.RestaurantId == restaurantId)
            .Select(staff => staff.UserId)
            .ToListAsync(cancellationToken);
        return ownerIds.Concat(staffIds).Distinct().ToList();
    }

    public async Task<List<RestaurantAnalyticsOrderRecord>> GetAnalyticsOrdersAsync(
        Guid restaurantId,
        DateTime fromUtc,
        DateTime toUtcExclusive,
        CancellationToken cancellationToken = default)
    {
        return await _context.Orders
            .AsNoTracking()
            .Where(order => order.RestaurantId == restaurantId
                && order.OrderDetail != null
                && order.CreatedAt >= fromUtc
                && order.CreatedAt < toUtcExclusive)
            .Select(order => new RestaurantAnalyticsOrderRecord
            {
                OrderId = order.Id,
                OrderCode = order.OrderCode,
                CreatedAtUtc = order.CreatedAt,
                ActualDeliveryTimeUtc = order.OrderDetail.ActualDeliveryTime,
                Status = order.OrderDetail.Status,
                Subtotal = order.Subtotal,
                FoodDiscountAmount = order.FoodDiscountAmount,
                VoucherScope = order.Voucher != null ? (VoucherScope?)order.Voucher.Scope : null,
                CancelReason = order.OrderDetail.CancelReason,
                CancelledByAction = order.OrderStatusHistories
                    .Where(history => history.Status == OrderStatus.Cancelled)
                    .OrderByDescending(history => history.ChangedAt)
                    .Select(history => (OrderActionBy?)history.ActionBy)
                    .FirstOrDefault(),
                Items = order.OrderItems.Select(item => new RestaurantAnalyticsOrderItemRecord
                {
                    ProductId = item.ProductId,
                    ProductName = item.ProductName,
                    ProductImage = item.ProductImage,
                    Quantity = item.Quantity,
                    UnitPrice = item.UnitPrice,
                    UnitCostSnapshot = item.UnitCostSnapshot,
                    IsRemoved = item.IsRemoved,
                    RemoveReason = item.RemoveReason
                }).ToList()
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<List<RestaurantProductCostRecord>> GetRestaurantProductCostsAsync(
        Guid restaurantId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Products
            .AsNoTracking()
            .Where(product => product.RestaurantId == restaurantId)
            .Select(product => new RestaurantProductCostRecord
            {
                ProductId = product.Id,
                Name = product.Name,
                CategoryName = product.Category != null ? product.Category.Name : string.Empty,
                Price = product.Price,
                CostPrice = product.CostPrice,
                PrimaryImage = product.ProductImages
                    .OrderByDescending(image => image.IsMain)
                    .ThenBy(image => image.DisplayOrder)
                    .Select(image => image.ImageUrl)
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(Restaurant restaurant) =>
        await _context.Restaurants.AddAsync(restaurant);

    public async Task<(List<Restaurant> Items, int TotalCount)> GetAllForAdminAsync(int page, int pageSize, RestaurantApplicationStatus? status)
    {
        var query = _context.Restaurants
            .AsNoTracking()
            .Include(restaurant => restaurant.Owner)
            .AsQueryable();
        if (status.HasValue)
            query = query.Where(restaurant => restaurant.ApplicationStatus == status.Value);

        var totalCount = await query.CountAsync();
        var items = await query
            .OrderByDescending(restaurant => restaurant.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
        return (items, totalCount);
    }

    public async Task UpdateAsync(Restaurant restaurant)
    {
        _context.Update(restaurant);
        await Task.CompletedTask;
    }
}