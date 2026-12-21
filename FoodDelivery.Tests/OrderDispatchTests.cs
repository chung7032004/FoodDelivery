using FoodDelivery.Common;
using FoodDelivery.DTOs.Notification;
using FoodDelivery.Entities;
using FoodDelivery.Repositories;
using FoodDelivery.Repositories.Implements;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Implements;
using FoodDelivery.Service.Implements.StateMachine;
using FoodDelivery.Service.Interfaces;
using FoodDelivery.Service.StateMachine;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace FoodDelivery.Tests;

public class OrderDispatchTests
{
    [Fact]
    public void PickupRequiresAnAssignedShipper()
    {
        var stateMachine = new OrderStateMachine();
        var order = new Order
        {
            OrderDetail = new OrderDetail
            {
                Status = OrderStatus.ReadyForPickup
            }
        };

        Assert.False(stateMachine.CanTransition(
            OrderStatus.ReadyForPickup,
            OrderAction.Pickup,
            ActorRole.Shipper,
            order));

        order.OrderDetail.ShipperId = Guid.NewGuid();

        Assert.True(stateMachine.CanTransition(
            OrderStatus.ReadyForPickup,
            OrderAction.Pickup,
            ActorRole.Shipper,
            order));
    }

    [Fact]
    public void DeliveryFailedTransitionsShippingToCancelledForShipper()
    {
        var stateMachine = new OrderStateMachine();
        var order = new Order
        {
            OrderDetail = new OrderDetail
            {
                Status = OrderStatus.Shipping,
                ShipperId = Guid.NewGuid()
            }
        };

        Assert.True(stateMachine.CanTransition(
            OrderStatus.Shipping,
            OrderAction.DeliveryFailed,
            ActorRole.Shipper,
            order));
        Assert.Equal(
            OrderStatus.Cancelled,
            stateMachine.GetNextStatus(
                OrderStatus.Shipping,
                OrderAction.DeliveryFailed,
                ActorRole.Shipper,
                order));
    }

    [Fact]
    public async Task ShipperCanAcceptSearchingOrderBeforeFoodIsReady()
    {
        await using var database = await DispatchDatabase.CreateAsync(OrderStatus.Preparing, DispatchStatus.Searching);
        await using var context = database.CreateContext();
        var service = CreateShipperService(context);

        var result = await service.AcceptOrderAsync(database.OrderId, database.FirstShipperUserId);
        var detail = await context.OrderDetails.SingleAsync();

        Assert.True(result.IsSuccess);
        Assert.Equal(database.FirstShipperId, detail.ShipperId);
        Assert.Equal(DispatchStatus.Assigned, detail.DispatchStatus);
        Assert.NotNull(detail.ShipperAssignedAt);
    }

    [Fact]
    public async Task ShipperCannotAcceptOwnOrder()
    {
        await using var database = await DispatchDatabase.CreateAsync(
            OrderStatus.Confirmed,
            DispatchStatus.Searching,
            shipperIsOrderCustomer: true);
        await using var context = database.CreateContext();
        var service = CreateShipperService(context);

        var result = await service.AcceptOrderAsync(database.OrderId, database.FirstShipperUserId);
        var detail = await context.OrderDetails.SingleAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal("SHIPPER_CANNOT_ACCEPT_OWN_ORDER", result.ErrorCode);
        Assert.Null(detail.ShipperId);
        Assert.Equal(DispatchStatus.Searching, detail.DispatchStatus);
    }

    [Fact]
    public async Task ShipperDoesNotSeeOwnOrderAsAvailable()
    {
        await using var database = await DispatchDatabase.CreateAsync(
            OrderStatus.Confirmed,
            DispatchStatus.Searching,
            shipperIsOrderCustomer: true);
        await using var context = database.CreateContext();
        var service = CreateShipperService(context);

        var availableOrders = await service.GetAvailableOrdersAsync(database.FirstShipperUserId);

        Assert.Empty(availableOrders);
    }

    [Fact]
    public async Task ShipperWithAnActiveDeliveryCannotAcceptAnotherOrder()
    {
        await using var database = await DispatchDatabase.CreateAsync(
            OrderStatus.Confirmed,
            DispatchStatus.Searching,
            addActiveDelivery: true);
        await using var context = database.CreateContext();
        var service = CreateShipperService(context);

        var result = await service.AcceptOrderAsync(database.OrderId, database.FirstShipperUserId);
        var detail = await context.OrderDetails.SingleAsync(order => order.OrderId == database.OrderId);

        Assert.False(result.IsSuccess);
        Assert.Equal("SHIPPER_BUSY", result.ErrorCode);
        Assert.Null(detail.ShipperId);
        Assert.Equal(DispatchStatus.Searching, detail.DispatchStatus);
    }

    [Fact]
    public async Task ConcurrentAcceptsAssignOrderToOnlyOneShipper()
    {
        await using var database = await DispatchDatabase.CreateAsync(OrderStatus.Confirmed, DispatchStatus.Searching, addSecondShipper: true);

        var results = await Task.WhenAll(
            AcceptInNewContext(database, database.FirstShipperUserId),
            AcceptInNewContext(database, database.SecondShipperUserId));

        await using var verifyContext = database.CreateContext();
        var detail = await verifyContext.OrderDetails.SingleAsync();

        Assert.Single(results.Where(result => result.IsSuccess));
        Assert.Equal(DispatchStatus.Assigned, detail.DispatchStatus);
        Assert.Contains(detail.ShipperId, new Guid?[] { database.FirstShipperId, database.SecondShipperId });
    }

    [Fact]
    public async Task PickupIsRejectedForShipperWhoWasNotAssigned()
    {
        await using var database = await DispatchDatabase.CreateAsync(OrderStatus.ReadyForPickup, DispatchStatus.Searching);
        await using var context = database.CreateContext();
        var service = CreateShipperService(context);

        var result = await service.ConfirmPickUpAsync(database.OrderId, database.FirstShipperUserId);
        var detail = await context.OrderDetails.SingleAsync();

        Assert.False(result.IsSuccess);
        Assert.Equal("SHIPPER_NOT_ASSIGNED", result.ErrorCode);
        Assert.Equal(OrderStatus.ReadyForPickup, detail.Status);
        Assert.Null(detail.ShipperId);
    }

    [Fact]
    public async Task PickupBeforeFoodIsReadyReturnsClearError()
    {
        await using var database = await DispatchDatabase.CreateAsync(
            OrderStatus.Preparing,
            DispatchStatus.Assigned,
            assignedShipper: 1);
        await using var context = database.CreateContext();
        var service = CreateShipperService(context);

        var result = await service.ConfirmPickUpAsync(database.OrderId, database.FirstShipperUserId);

        Assert.False(result.IsSuccess);
        Assert.Equal("FOOD_NOT_READY", result.ErrorCode);
        Assert.Equal("Món chưa sẵn sàng để lấy.", result.Message);
    }

    [Fact]
    public async Task ShipperReleaseReturnsUnpickedOrderToSearching()
    {
        await using var database = await DispatchDatabase.CreateAsync(
            OrderStatus.Preparing,
            DispatchStatus.Assigned,
            assignedShipper: 1);
        await using var context = database.CreateContext();
        var service = CreateShipperService(context);

        var result = await service.ReleaseOrderAsync(database.OrderId, database.FirstShipperUserId, "Không thể chờ món.");
        var detail = await context.OrderDetails.SingleAsync();

        Assert.True(result.IsSuccess);
        Assert.Null(detail.ShipperId);
        Assert.Equal(DispatchStatus.Searching, detail.DispatchStatus);
        Assert.Equal(1, detail.ShipperReleaseCount);
        Assert.Equal("Không thể chờ món.", detail.LastShipperReleaseReason);
    }

    private static async Task<Result> AcceptInNewContext(DispatchDatabase database, Guid userId)
    {
        await using var context = database.CreateContext();
        return await CreateShipperService(context).AcceptOrderAsync(database.OrderId, userId);
    }

    private static ShipperService CreateShipperService(FoodContext context)
    {
        var notificationService = new Mock<INotificationService>();
        notificationService
            .Setup(service => service.CreateNotificationAsync(
                It.IsAny<Guid>(),
                It.IsAny<NotificationRequest>()))
            .ReturnsAsync(Result<NotificationResponse>.Success(new NotificationResponse()));
        var userRepository = new Mock<IUserRepository>();
        userRepository
            .Setup(repository => repository.IsActiveAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var restaurantRepository = new Mock<IRestaurantRepository>();
        restaurantRepository
            .Setup(repository => repository.GetNotificationRecipientIdsAsync(
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Guid>());

        return new ShipperService(
            new ShipperRepository(context),
            Mock.Of<IRoleRepository>(),
            userRepository.Object,
            notificationService.Object,
            new OrderStateMachine(),
            new WalletService(new WalletRepository(context), new UnitOfWork(context)),
            restaurantRepository.Object,
            new UnitOfWork(context));
    }

    private sealed class DispatchDatabase : IAsyncDisposable
    {
        private readonly string _connectionString;
        private readonly SqliteConnection _keepAliveConnection;

        private DispatchDatabase(string connectionString, SqliteConnection keepAliveConnection)
        {
            _connectionString = connectionString;
            _keepAliveConnection = keepAliveConnection;
        }

        public Guid OrderId { get; private set; }
        public Guid FirstShipperId { get; private set; }
        public Guid FirstShipperUserId { get; private set; }
        public Guid SecondShipperId { get; private set; }
        public Guid SecondShipperUserId { get; private set; }

        public static async Task<DispatchDatabase> CreateAsync(
            OrderStatus status,
            DispatchStatus dispatchStatus,
            int assignedShipper = 0,
            bool addSecondShipper = false,
            bool addActiveDelivery = false,
            bool shipperIsOrderCustomer = false)
        {
            var connectionString = $"Data Source=dispatch-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
            var keepAliveConnection = new SqliteConnection(connectionString);
            await keepAliveConnection.OpenAsync();
            var database = new DispatchDatabase(connectionString, keepAliveConnection);

            await using var context = database.CreateContext();
            await context.Database.EnsureCreatedAsync();

            var owner = NewUser();
            var firstShipperUser = NewUser();
            var customer = shipperIsOrderCustomer ? firstShipperUser : NewUser();
            var firstShipper = NewShipper(firstShipperUser);
            var restaurant = new Restaurant
            {
                Owner = owner,
                OwnerId = owner.Id,
                Name = "Test restaurant",
                Address = "Test address",
                Phone = "0900000000"
            };
            var order = new Order
            {
                Customer = customer,
                CustomerId = customer.Id,
                Restaurant = restaurant,
                RestaurantId = restaurant.Id,
                OrderCode = Guid.NewGuid().ToString("N"),
                ShippingAddress = "Test delivery address",
                ReceiverName = "Customer",
                ReceiverPhone = "0900000001",
                OrderDetail = new OrderDetail
                {
                    Status = status,
                    DispatchStatus = dispatchStatus
                }
            };
            order.OrderDetail.Order = order;
            order.OrderDetail.ShipperId = assignedShipper == 1 ? firstShipper.Id : null;
            order.OrderDetail.Shipper = assignedShipper == 1 ? firstShipper : null;

            context.AddRange(owner, customer, firstShipperUser, firstShipper, restaurant, order);
            if (addActiveDelivery)
            {
                var activeDelivery = new Order
                {
                    Customer = customer,
                    CustomerId = customer.Id,
                    Restaurant = restaurant,
                    RestaurantId = restaurant.Id,
                    OrderCode = Guid.NewGuid().ToString("N"),
                    ShippingAddress = "Active delivery address",
                    ReceiverName = "Customer",
                    ReceiverPhone = "0900000002",
                    OrderDetail = new OrderDetail
                    {
                        Status = OrderStatus.Shipping,
                        DispatchStatus = DispatchStatus.Assigned,
                        Shipper = firstShipper,
                        ShipperId = firstShipper.Id
                    }
                };
                activeDelivery.OrderDetail.Order = activeDelivery;
                context.Add(activeDelivery);
            }
            if (addSecondShipper)
            {
                var secondShipperUser = NewUser();
                var secondShipper = NewShipper(secondShipperUser);
                context.AddRange(secondShipperUser, secondShipper);
                database.SecondShipperId = secondShipper.Id;
                database.SecondShipperUserId = secondShipperUser.Id;
            }

            await context.SaveChangesAsync();
            database.OrderId = order.Id;
            database.FirstShipperId = firstShipper.Id;
            database.FirstShipperUserId = firstShipperUser.Id;
            return database;
        }

        public FoodContext CreateContext()
        {
            var options = new DbContextOptionsBuilder<FoodContext>()
                .UseSqlite(_connectionString)
                .Options;
            return new FoodContext(options);
        }

        public async ValueTask DisposeAsync()
        {
            await _keepAliveConnection.DisposeAsync();
        }

        private static User NewUser()
        {
            return new User
            {
                FullName = "Test user",
                Email = $"{Guid.NewGuid():N}@example.test",
                Phone = "0900000000",
                CreatedAt = DateTime.UtcNow
            };
        }

        private static Shipper NewShipper(User user)
        {
            return new Shipper
            {
                User = user,
                UserId = user.Id,
                Status = ShipperStatus.Approved,
                IsActive = true,
                IsAvailable = true
            };
        }
    }
}
