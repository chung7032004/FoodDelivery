using FoodDelivery.Entities;
using FoodDelivery.Repositories.Implementations;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Tests;

public class RestaurantRepositoryTests
{
    [Fact]
    public async Task GetReviewSummaryCountsOnlyVisibleReviewsForThatRestaurant()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
            .UseSqlite(connection)
            .Options);
        await context.Database.EnsureCreatedAsync();

        var owner = CreateUser("owner");
        var customer = CreateUser("customer");
        var restaurant = CreateRestaurant(owner, "Review summary restaurant");
        var otherRestaurant = CreateRestaurant(CreateUser("other-owner"), "Other restaurant");
        var category = new Category
        {
            Name = "Test category",
            Restaurant = restaurant,
            CreatedAt = DateTime.UtcNow
        };
        var otherCategory = new Category
        {
            Name = "Other category",
            Restaurant = otherRestaurant,
            CreatedAt = DateTime.UtcNow
        };
        var product = new Product
        {
            Id = Guid.NewGuid(),
            Name = "Test dish",
            Restaurant = restaurant,
            Category = category
        };
        var otherProduct = new Product
        {
            Id = Guid.NewGuid(),
            Name = "Other dish",
            Restaurant = otherRestaurant,
            Category = otherCategory
        };
        context.Users.AddRange(owner, customer, otherRestaurant.Owner!);
        context.Restaurants.AddRange(restaurant, otherRestaurant);
        context.Categories.AddRange(category, otherCategory);
        context.Products.AddRange(product, otherProduct);

        var reviews = new[]
        {
            CreateReview(restaurant, product, customer, 5, isHidden: false),
            CreateReview(restaurant, product, customer, 3, isHidden: false),
            CreateReview(restaurant, product, customer, 1, isHidden: true),
            CreateReview(otherRestaurant, otherProduct, customer, 1, isHidden: false)
        };
        context.Reviews.AddRange(reviews);
        await context.SaveChangesAsync();

        var summary = await new RestaurantRepository(context).GetReviewSummaryAsync(restaurant.Id);

        Assert.Equal(4d, summary.AverageRating);
        Assert.Equal(2, summary.ReviewCount);
    }

    private static User CreateUser(string name) => new()
    {
        FullName = name,
        Email = $"{name}-{Guid.NewGuid():N}@example.test",
        Phone = "0900000000"
    };

    private static Restaurant CreateRestaurant(User owner, string name) => new()
    {
        Owner = owner,
        OwnerId = owner.Id,
        Name = name,
        Address = "Test address",
        Phone = "0900000000",
        ApplicationStatus = RestaurantApplicationStatus.Approved
    };

    private static Review CreateReview(
        Restaurant restaurant,
        Product product,
        User customer,
        int rating,
        bool isHidden)
    {
        var order = new Order
        {
            Customer = customer,
            Restaurant = restaurant,
            OrderCode = $"TEST-{Guid.NewGuid():N}",
            ShippingAddress = "Test address",
            ReceiverName = "Test customer",
            ReceiverPhone = "0900000000",
            OrderDetail = new OrderDetail { Status = OrderStatus.Completed }
        };
        var orderItem = new OrderItem
        {
            Order = order,
            ProductId = product.Id,
            ProductName = product.Name
        };
        return new Review
        {
            OrderItem = orderItem,
            Product = product,
            Customer = customer,
            Restaurant = restaurant,
            Rating = rating,
            IsHidden = isHidden
        };
    }
}
