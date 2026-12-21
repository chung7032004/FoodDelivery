using FoodDelivery.Entities;
using FoodDelivery.Repositories;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Implementations;
using FoodDelivery.Service.Interfaces;
using Moq;

namespace FoodDelivery.Tests;

public class RestaurantServiceTests
{
    [Fact]
    public async Task GetPublicRestaurantIncludesReviewSummary()
    {
        var restaurant = new Restaurant
        {
            ApplicationStatus = RestaurantApplicationStatus.Approved,
            Name = "Test restaurant",
            OpenTime = TimeSpan.Zero,
            CloseTime = TimeSpan.FromHours(23)
        };
        var repository = new Mock<IRestaurantRepository>();
        repository.Setup(repo => repo.GetByIdAsync(restaurant.Id)).ReturnsAsync(restaurant);
        repository.Setup(repo => repo.GetReviewSummaryAsync(restaurant.Id)).ReturnsAsync((4.25, 8));

        var service = new RestaurantService(
            repository.Object,
            new Mock<IUserRepository>().Object,
            new Mock<IRoleRepository>().Object,
            new Mock<INotificationService>().Object,
            new Mock<IUnitOfWork>().Object);

        var result = await service.GetPublicRestaurantAsync(restaurant.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(4.25, result.Data!.AverageRating);
        Assert.Equal(8, result.Data.ReviewCount);
    }
}
