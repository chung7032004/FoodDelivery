using FoodDelivery.Entities;

namespace FoodDelivery.Repositories.Interfaces;
public interface IRestaurantRepository
{
    Task<Restaurant?> GetByIdAsync(Guid restaurantId);
    Task<(double AverageRating, int ReviewCount)> GetReviewSummaryAsync(Guid restaurantId);
    Task<Restaurant?> GetRestaurantByUserIdAsync(Guid userId);
    Task<Restaurant?> GetStatusByIdAsync(Guid restaurantId);
    Task<bool> IsApprovedAsync(Guid restaurantId, CancellationToken cancellationToken = default);
    Task<List<Guid>> GetNotificationRecipientIdsAsync(Guid restaurantId, CancellationToken cancellationToken = default);
    Task AddAsync(Restaurant restaurant);
    Task<(List<Restaurant> Items, int TotalCount)> GetAllForAdminAsync(int page, int pageSize, RestaurantApplicationStatus? status);
    Task UpdateAsync(Restaurant restaurant);
}