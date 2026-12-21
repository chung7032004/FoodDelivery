using FoodDelivery.Entities;
using FoodDelivery.DTOs.Review;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Repositories.Implementations;
public class ReviewRepository : IReviewRepository
{
    private readonly FoodContext _context;
    public ReviewRepository(FoodContext context)
    {
        _context = context;
    }
    public async Task<OrderItem?> GetOrderItemWithOrderAsync(Guid orderItemId)
    {
        return await _context.OrderItems.Include(oi=>oi.Order)
            .ThenInclude(order => order.OrderDetail)
            .FirstOrDefaultAsync(oi => oi.Id == orderItemId);
    }
    public async Task<Order?> GetOrderForReviewAsync(Guid orderId)
    {
        return await _context.Orders
            .AsNoTracking()
            .Include(order => order.OrderDetail)
            .Include(order => order.OrderItems)
                .ThenInclude(orderItem => orderItem.Review)
            .FirstOrDefaultAsync(order => order.Id == orderId);
    }
    public async Task<List<Review>> GetMyReviewAsync(Guid customerId, int page, int pageSize)
    {
        return await _context.Reviews.AsNoTracking()
            .Where(r => r.CustomerId == customerId && !r.IsHidden)
            .Include(r => r.Product)
                .ThenInclude(p => p.ProductImages)
            .OrderByDescending(r => r.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
    }
    public async Task<bool> ExistsByOrderItemIdAsync(Guid orderItemId)
    {
        return await _context.Reviews.AnyAsync(review => review.OrderItemId == orderItemId);
    }
    public async Task AddAsync (Review review)
    {
        await _context.Reviews.AddAsync(review);
    }
    public async Task AddRangeAsync(IEnumerable<Review> reviews)
    {
        await _context.Reviews.AddRangeAsync(reviews);
    }
    public async Task UpdateAsync (Review review)
    {
        _context.Reviews.Update(review);
        await Task.CompletedTask;
    }
    public async Task DeleteAsync(Review review)
    {
        _context.Reviews.Remove(review);
        await Task.CompletedTask;
    }
    public async Task<int> MyTotalCountReviewAsync(Guid customerId)
    {
        return await _context.Reviews.CountAsync(r => r.CustomerId == customerId && !r.IsHidden);
    }
    public async Task<Review?> GetByIdAsync(Guid reviewId)
    {
        return await _context.Reviews.FindAsync(reviewId);
    }
    public async Task<List<Review>> GetProductReviewsAsync(Guid productId, int page, int pageSize)
    {
        return await _context.Reviews.AsNoTracking()
            .Where(r=>r.ProductId == productId && !r.IsHidden)
            .Include(r=>r.Customer)
            .OrderByDescending(r=>r.CreatedAt)
            .Skip((page-1)*pageSize)
            .Take(pageSize)
            .ToListAsync();
    }
    public async Task<int> TotalCountReviewByProductAsync(Guid productId)
    {
        return await _context.Reviews.CountAsync(review => review.ProductId == productId && !review.IsHidden);
    }
    public async Task<List<Review>> GetAllReviewsAsync(int ? rating, bool ? isHidden, int page, int pageSize)
    {
        var query =  _context.Reviews
            .AsNoTracking()
            .Include(r=>r.Customer)
            .Include(r=>r.Product)
            .AsQueryable();
        if (rating.HasValue)
        {
            query = query.Where(r=>r.Rating == rating.Value);
        }
        if (isHidden.HasValue)
        {
            query = query.Where(r=>r.IsHidden == isHidden);
        }
        var reviews = await query
            .OrderByDescending(r=>r.CreatedAt)
            .Skip((page -1 ) * pageSize)
            .Take(pageSize)
            .ToListAsync();  
        return reviews; 
    }

    public async Task<int> TotalCountReviewAsync(int? rating = null, bool? isHidden = null)
    {
        var query = _context.Reviews.AsQueryable();
        if (rating.HasValue)
            query = query.Where(r => r.Rating == rating.Value);
        if (isHidden.HasValue)
            query = query.Where(r => r.IsHidden == isHidden.Value);
        return await query.CountAsync();
    }
    public async Task<ReviewReportDto> GetReviewReportAsync(Guid? productId)
    {
        var query = _context.Reviews.AsQueryable();
        if (productId.HasValue)
            query = query.Where(r => r.ProductId == productId);

        var totalReviews = await query.CountAsync();
        var averageRating = totalReviews > 0 ? await query.AverageAsync(r => r.Rating) : 0;
        var hiddenCount = await query.CountAsync(r => r.IsHidden);
        var starGroups = await query
            .GroupBy(r=>r.Rating)
            .Select(g=> new KeyValuePair<int, int >(g.Key, g.Count()))
            .ToListAsync();
        var starCounts = Enumerable.Range(1, 5)
            .ToDictionary(
                rating => rating,
                rating => starGroups.FirstOrDefault(group => group.Key == rating).Value);

        return new ReviewReportDto
        {
            TotalReviews = totalReviews,
            AverageRating = Math.Round(averageRating, 1),
            StarCounts = starCounts,
            HiddenReviewsCount = hiddenCount
        };
    }
}