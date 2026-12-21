using FoodDelivery.Common;
using FoodDelivery.DTOs.Notification;
using FoodDelivery.DTOs.Review;
using FoodDelivery.Entities;
using FoodDelivery.Repositories;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Implements;
using FoodDelivery.Service.Interfaces;
using Moq;

namespace FoodDelivery.Tests;

public class ReviewServiceTests
{
    [Fact]
    public async Task AddOrderReviewsCreatesOneReviewPerEligibleOrderItem()
    {
        var customerId = Guid.NewGuid();
        var restaurantId = Guid.NewGuid();
        var orderItem = new OrderItem
        {
            ProductId = Guid.NewGuid(),
            ProductName = "Test dish"
        };
        var order = CreateCompletedOrder(customerId, restaurantId, orderItem);
        var repository = new Mock<IReviewRepository>();
        repository.Setup(repo => repo.GetOrderForReviewAsync(order.Id)).ReturnsAsync(order);
        List<Review>? addedReviews = null;
        repository.Setup(repo => repo.AddRangeAsync(It.IsAny<IEnumerable<Review>>()))
            .Callback<IEnumerable<Review>>(reviews => addedReviews = reviews.ToList())
            .Returns(Task.CompletedTask);
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(work => work.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        var users = new Mock<IUserRepository>();
        users.Setup(repo => repo.GetUsersByRoleAsync("admin")).ReturnsAsync(new List<User>());

        var service = CreateService(repository, unitOfWork, users);
        var result = await service.AddOrderReviewsAsync(
            order.Id,
            new OrderReviewCreateDto
            {
                Items = new List<ReviewCreateDto>
                {
                    new() { OrderItemId = orderItem.Id, Rating = 5, Comment = "Great" }
                }
            },
            customerId);

        Assert.True(result.IsSuccess);
        var review = Assert.Single(addedReviews!);
        Assert.Equal(orderItem.Id, review.OrderItemId);
        Assert.Equal(orderItem.ProductId, review.ProductId);
        Assert.Equal(customerId, review.CustomerId);
        Assert.Equal(restaurantId, review.RestaurantId);
        Assert.Equal(5, review.Rating);
        unitOfWork.Verify(work => work.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AddOrderReviewsRejectsRemovedItemsWithoutSavingAnyReview()
    {
        var customerId = Guid.NewGuid();
        var eligibleItem = new OrderItem
        {
            ProductId = Guid.NewGuid(),
            ProductName = "Eligible dish"
        };
        var removedItem = new OrderItem
        {
            ProductId = Guid.NewGuid(),
            IsRemoved = true
        };
        var order = CreateCompletedOrder(customerId, Guid.NewGuid(), eligibleItem, removedItem);
        var repository = new Mock<IReviewRepository>();
        repository.Setup(repo => repo.GetOrderForReviewAsync(order.Id)).ReturnsAsync(order);
        var unitOfWork = new Mock<IUnitOfWork>();
        var users = new Mock<IUserRepository>();
        var service = CreateService(repository, unitOfWork, users);

        var result = await service.AddOrderReviewsAsync(
            order.Id,
            new OrderReviewCreateDto
            {
                Items = new List<ReviewCreateDto>
                {
                    new() { OrderItemId = eligibleItem.Id, Rating = 5 },
                    new() { OrderItemId = removedItem.Id, Rating = 4 }
                }
            },
            customerId);

        Assert.False(result.IsSuccess);
        Assert.Equal("ORDER_ITEM_NOT_REVIEWABLE", result.ErrorCode);
        repository.Verify(repo => repo.AddRangeAsync(It.IsAny<IEnumerable<Review>>()), Times.Never);
        unitOfWork.Verify(work => work.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AddOrderReviewsRejectsDuplicateItemsInRequest()
    {
        var orderItemId = Guid.NewGuid();
        var repository = new Mock<IReviewRepository>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var service = CreateService(repository, unitOfWork, new Mock<IUserRepository>());

        var result = await service.AddOrderReviewsAsync(
            Guid.NewGuid(),
            new OrderReviewCreateDto
            {
                Items = new List<ReviewCreateDto>
                {
                    new() { OrderItemId = orderItemId, Rating = 4 },
                    new() { OrderItemId = orderItemId, Rating = 5 }
                }
            },
            Guid.NewGuid());

        Assert.False(result.IsSuccess);
        Assert.Equal("DUPLICATE_ORDER_ITEMS", result.ErrorCode);
        repository.Verify(repo => repo.GetOrderForReviewAsync(It.IsAny<Guid>()), Times.Never);
        unitOfWork.Verify(work => work.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(OrderStatus.Preparing, false, "ORDER_NOT_COMPLETED")]
    [InlineData(OrderStatus.Completed, true, "FORBIDDEN")]
    public async Task AddOrderReviewsRequiresCompletedOrderOwnedByCustomer(
        OrderStatus status,
        bool customerMismatch,
        string errorCode)
    {
        var customerId = Guid.NewGuid();
        var ownerId = customerMismatch ? Guid.NewGuid() : customerId;
        var order = CreateCompletedOrder(ownerId, Guid.NewGuid(), new OrderItem());
        order.OrderDetail.Status = status;
        var repository = new Mock<IReviewRepository>();
        repository.Setup(repo => repo.GetOrderForReviewAsync(order.Id)).ReturnsAsync(order);
        var service = CreateService(
            repository,
            new Mock<IUnitOfWork>(),
            new Mock<IUserRepository>());

        var result = await service.AddOrderReviewsAsync(
            order.Id,
            new OrderReviewCreateDto
            {
                Items = new List<ReviewCreateDto>
                {
                    new() { OrderItemId = order.OrderItems.Single().Id, Rating = 3 }
                }
            },
            customerId);

        Assert.False(result.IsSuccess);
        Assert.Equal(errorCode, result.ErrorCode);
    }

    [Fact]
    public async Task AddOrderReviewsNormalizesCommentsAndLinksAdminsToReviewPage()
    {
        var customerId = Guid.NewGuid();
        var restaurantId = Guid.NewGuid();
        var adminId = Guid.NewGuid();
        var item1 = new OrderItem { ProductId = Guid.NewGuid(), ProductName = "Bún bò" };
        var item2 = new OrderItem { ProductId = Guid.NewGuid(), ProductName = "Trà đá" };
        var order = CreateCompletedOrder(customerId, restaurantId, item1, item2);

        var repository = new Mock<IReviewRepository>();
        repository.Setup(repo => repo.GetOrderForReviewAsync(order.Id)).ReturnsAsync(order);
        List<Review>? addedReviews = null;
        repository.Setup(repo => repo.AddRangeAsync(It.IsAny<IEnumerable<Review>>()))
            .Callback<IEnumerable<Review>>(reviews => addedReviews = reviews.ToList())
            .Returns(Task.CompletedTask);
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(work => work.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(2);
        var users = new Mock<IUserRepository>();
        users.Setup(repo => repo.GetUsersByRoleAsync("admin"))
            .ReturnsAsync(new List<User> { new() { Id = adminId } });
        var notifications = new Mock<INotificationService>();
        notifications.Setup(s => s.CreateNotificationAsync(adminId, It.IsAny<NotificationRequest>()))
            .ReturnsAsync(Result<NotificationResponse>.Success(new NotificationResponse()));

        var service = new ReviewService(repository.Object, unitOfWork.Object, notifications.Object, users.Object);
        var result = await service.AddOrderReviewsAsync(
            order.Id,
            new OrderReviewCreateDto
            {
                Items = new List<ReviewCreateDto>
                {
                    new() { OrderItemId = item1.Id, Rating = 5, Comment = "  Ngon lắm  " },
                    new() { OrderItemId = item2.Id, Rating = 4, Comment = "   " }
                }
            },
            customerId);

        Assert.True(result.IsSuccess);
        Assert.Equal("Ngon lắm", addedReviews![0].Comment);
        Assert.Null(addedReviews[1].Comment);
        notifications.Verify(
            s => s.CreateNotificationAsync(
                adminId,
                It.Is<NotificationRequest>(req => req.Link == "/admin/reviews")),
            Times.Exactly(2));
    }

    [Fact]
    public async Task AddOrderReviewsRejectsAlreadyReviewedItem()
    {
        var customerId = Guid.NewGuid();
        var item = new OrderItem
        {
            ProductId = Guid.NewGuid(),
            ProductName = "Phở bò",
            Review = new Review { Rating = 5 }
        };
        var order = CreateCompletedOrder(customerId, Guid.NewGuid(), item);
        var repository = new Mock<IReviewRepository>();
        repository.Setup(repo => repo.GetOrderForReviewAsync(order.Id)).ReturnsAsync(order);
        var unitOfWork = new Mock<IUnitOfWork>();
        var service = CreateService(repository, unitOfWork, new Mock<IUserRepository>());

        var result = await service.AddOrderReviewsAsync(
            order.Id,
            new OrderReviewCreateDto
            {
                Items = new List<ReviewCreateDto> { new() { OrderItemId = item.Id, Rating = 4 } }
            },
            customerId);

        Assert.False(result.IsSuccess);
        Assert.Equal("ORDER_ITEM_ALREADY_REVIEWED", result.ErrorCode);
        unitOfWork.Verify(work => work.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateReviewValidatesRatingAndEditWindow()
    {
        var customerId = Guid.NewGuid();
        var expiredReview = new Review
        {
            CustomerId = customerId,
            Rating = 4,
            CreatedAt = DateTime.UtcNow.AddDays(-4)
        };
        var repository = new Mock<IReviewRepository>();
        repository.Setup(repo => repo.GetByIdAsync(expiredReview.Id)).ReturnsAsync(expiredReview);
        var service = CreateService(repository, new Mock<IUnitOfWork>(), new Mock<IUserRepository>());

        var invalidRating = await service.UpdateReviewAsync(
            customerId,
            expiredReview.Id,
            new ReviewUpdateDto { Rating = 6, Comment = "Test" });
        Assert.False(invalidRating.IsSuccess);
        Assert.Equal("RATING_INVALID", invalidRating.ErrorCode);

        var expired = await service.UpdateReviewAsync(
            customerId,
            expiredReview.Id,
            new ReviewUpdateDto { Rating = 5, Comment = "Updated" });
        Assert.False(expired.IsSuccess);
        Assert.Equal("REVIEW_EDIT_EXPIRED", expired.ErrorCode);
    }

    [Fact]
    public async Task UpdateReviewNormalizesCommentAndSetsUpdatedAt()
    {
        var customerId = Guid.NewGuid();
        var review = new Review
        {
            CustomerId = customerId,
            Rating = 3,
            Comment = "Old",
            CreatedAt = DateTime.UtcNow.AddHours(-2)
        };
        var repository = new Mock<IReviewRepository>();
        repository.Setup(repo => repo.GetByIdAsync(review.Id)).ReturnsAsync(review);
        repository.Setup(repo => repo.UpdateAsync(review)).Returns(Task.CompletedTask);
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(work => work.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        var service = CreateService(repository, unitOfWork, new Mock<IUserRepository>());

        var result = await service.UpdateReviewAsync(
            customerId,
            review.Id,
            new ReviewUpdateDto { Rating = 5, Comment = "  Rất ngon  " });

        Assert.True(result.IsSuccess);
        Assert.Equal(5, review.Rating);
        Assert.Equal("Rất ngon", review.Comment);
        Assert.NotNull(review.UpdatedAt);
        unitOfWork.Verify(work => work.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    private static ReviewService CreateService(
        Mock<IReviewRepository> repository,
        Mock<IUnitOfWork> unitOfWork,
        Mock<IUserRepository> users) =>
        new(repository.Object, unitOfWork.Object, new Mock<INotificationService>().Object, users.Object);

    private static Order CreateCompletedOrder(Guid customerId, Guid restaurantId, params OrderItem[] items)
    {
        var order = new Order
        {
            CustomerId = customerId,
            RestaurantId = restaurantId,
            OrderDetail = new OrderDetail
            {
                Status = OrderStatus.Completed
            },
            OrderItems = items
        };
        foreach (var item in items)
        {
            item.OrderId = order.Id;
        }
        return order;
    }
}
