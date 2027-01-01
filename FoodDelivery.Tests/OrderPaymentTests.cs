using FoodDelivery.Common;
using FoodDelivery.DTOs.Notification;
using FoodDelivery.Entities;
using FoodDelivery.Repositories;
using FoodDelivery.Repositories.Implementations;
using FoodDelivery.Repositories.Implements;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Implementations;
using FoodDelivery.Service.Implements;
using FoodDelivery.Service.Implements.StateMachine;
using FoodDelivery.Service.Interfaces;
using FoodDelivery.Service.Interfaces.IPayment;
using FoodDelivery.Service.Interfaces.IShipping;
using FoodDelivery.Service.StateMachine;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace FoodDelivery.Tests;

public class OrderPaymentTests
{
    [Fact]
    public async Task SuccessfulPaymentForCancelledOrderIsRefundedToWalletOnce()
    {
        await using var database = await PaymentDatabase.CreateAsync();
        var notificationService = new Mock<INotificationService>();
        notificationService
            .Setup(service => service.CreateNotificationAsync(
                It.IsAny<Guid>(),
                It.IsAny<NotificationRequest>()))
            .ReturnsAsync(Result<NotificationResponse>.Success(new NotificationResponse()));
        var userRepository = new Mock<IUserRepository>();
        userRepository
            .Setup(repository => repository.GetUsersByRoleAsync("admin"))
            .ReturnsAsync(new List<User>());

        var service = new OrderService(
            Mock.Of<IProductRepository>(),
            new OrderRepository(database.Context),
            Mock.Of<ICartItemRepository>(),
            Mock.Of<IAddressRepository>(),
            Mock.Of<IRestaurantRepository>(),
            notificationService.Object,
            userRepository.Object,
            Mock.Of<IShipperRepository>(),
            new OrderStateMachine(),
            Mock.Of<IRoleRepository>(),
            Mock.Of<IStaffRepository>(),
            Mock.Of<IShippingEstimationService>(),
            Mock.Of<IPaymentGatewayResolver>(),
            new WalletService(new WalletRepository(database.Context), new UnitOfWork(database.Context)),
            new HttpContextAccessor(),
            new UnitOfWork(database.Context));

        var firstResult = await service.ProcessVnPayPaymentAsync(database.OrderId, 8_000);
        var duplicateResult = await service.ProcessVnPayPaymentAsync(database.OrderId, 8_000);

        Assert.True(firstResult.IsSuccess);
        Assert.True(duplicateResult.IsSuccess);
        Assert.Equal(PaymentStatus.Refunded, await database.Context.OrderDetails
            .Where(detail => detail.OrderId == database.OrderId)
            .Select(detail => detail.PaymentStatus)
            .SingleAsync());
        Assert.Equal(80m, (await new WalletService(
            new WalletRepository(database.Context),
            new UnitOfWork(database.Context)).GetBalanceAsync(database.CustomerId)).Data!.Balance);
        Assert.Single(await database.Context.WalletTransactions.ToListAsync());
    }

    [Fact]
    public async Task ConfirmOrder_BlocksUnpaidVnPayOrder()
    {
        await using var database = await PaymentDatabase.CreateAsync(
            orderStatus: OrderStatus.Pending,
            paymentStatus: PaymentStatus.Unpaid);

        var roleRepo = new Mock<IRoleRepository>();
        roleRepo.Setup(r => r.GetRolesByUserIdAsync(database.CustomerId))
            .ReturnsAsync(new List<Role> { new() { Id = FoodDelivery.Constants.RoleIds.Admin, Name = "Admin" } });

        var service = CreateOrderService(database, roleRepository: roleRepo.Object);

        var result = await service.ConfirmOrderAsync(database.CustomerId, database.OrderId, prepMinutes: 15);

        Assert.False(result.IsSuccess);
        Assert.Equal("PAYMENT_PENDING", result.ErrorCode);
        Assert.Equal(OrderStatus.Pending, await database.Context.OrderDetails
            .Where(d => d.OrderId == database.OrderId)
            .Select(d => d.Status)
            .SingleAsync());
    }

    [Fact]
    public async Task StaffRepository_HidesUnpaidPendingVnPayOrderFromRestaurantUntilPaid()
    {
        await using var database = await PaymentDatabase.CreateAsync(
            orderStatus: OrderStatus.Pending,
            paymentStatus: PaymentStatus.Unpaid);

        var staffRepo = new StaffRepository(database.Context);

        Assert.Empty(await staffRepo.GetPendingOrdersByRestaurant(database.RestaurantId));
        Assert.Empty(await staffRepo.GetOrdersByRestaurant(database.RestaurantId));

        var detail = await database.Context.OrderDetails.SingleAsync(d => d.OrderId == database.OrderId);
        detail.PaymentStatus = PaymentStatus.Paid;
        await database.Context.SaveChangesAsync();

        Assert.Single(await staffRepo.GetPendingOrdersByRestaurant(database.RestaurantId));
        Assert.Single(await staffRepo.GetOrdersByRestaurant(database.RestaurantId));
    }

    [Fact]
    public async Task RetryVnPayPayment_SucceedsWithin15MinutesWhenRestaurantOpenAndItemsAvailable()
    {
        await using var database = await PaymentDatabase.CreateAsync(
            orderStatus: OrderStatus.Pending,
            paymentStatus: PaymentStatus.Unpaid,
            createdAtUtc: DateTime.UtcNow.AddMinutes(-5),
            restaurantIsOpen: true,
            productIsAvailable: true);

        var gateway = new Mock<IPaymentGateway>();
        gateway.Setup(g => g.CreatePaymentUrlAsync(It.IsAny<Order>(), It.IsAny<HttpContext>()))
            .ReturnsAsync("https://sandbox.vnpayment.vn/paymentv2/vpcpay.html?vnp_TxnRef=fresh");

        var gatewayResolver = new Mock<IPaymentGatewayResolver>();
        gatewayResolver.Setup(r => r.GetGateway(PaymentMethod.VnPay)).Returns(gateway.Object);

        var httpContextAccessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        var service = CreateOrderService(
            database,
            paymentGatewayResolver: gatewayResolver.Object,
            httpContextAccessor: httpContextAccessor);

        var result = await service.RetryVnPayPaymentAsync(database.CustomerId, database.OrderId);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Data);
        Assert.Contains("sandbox.vnpayment.vn", result.Data!.PaymentUrl);
        gateway.Verify(g => g.CreatePaymentUrlAsync(It.IsAny<Order>(), It.IsAny<HttpContext>()), Times.Once);
    }

    [Fact]
    public async Task RetryVnPayPayment_CancelsWithoutChargingWhenItemBecomesUnavailableAtMinute14()
    {
        await using var database = await PaymentDatabase.CreateAsync(
            orderStatus: OrderStatus.Pending,
            paymentStatus: PaymentStatus.Unpaid,
            createdAtUtc: DateTime.UtcNow.AddMinutes(-14),
            restaurantIsOpen: true,
            productIsAvailable: false);

        var gateway = new Mock<IPaymentGateway>();
        var gatewayResolver = new Mock<IPaymentGatewayResolver>();
        gatewayResolver.Setup(r => r.GetGateway(PaymentMethod.VnPay)).Returns(gateway.Object);

        var voucherService = new Mock<IVoucherService>();
        var service = CreateOrderService(
            database,
            paymentGatewayResolver: gatewayResolver.Object,
            voucherService: voucherService.Object);

        var result = await service.RetryVnPayPaymentAsync(database.CustomerId, database.OrderId);

        Assert.False(result.IsSuccess);
        Assert.Equal("ITEMS_UNAVAILABLE_BEFORE_PAYMENT", result.ErrorCode);
        Assert.Equal(OrderStatus.Cancelled, await database.Context.OrderDetails
            .Where(d => d.OrderId == database.OrderId)
            .Select(d => d.Status)
            .SingleAsync());
        gateway.Verify(g => g.CreatePaymentUrlAsync(It.IsAny<Order>(), It.IsAny<HttpContext>()), Times.Never);
        voucherService.Verify(v => v.ReleaseForOrderAsync(database.OrderId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RetryVnPayPayment_AutoCancelsWhenPast15MinuteWindow()
    {
        await using var database = await PaymentDatabase.CreateAsync(
            orderStatus: OrderStatus.Pending,
            paymentStatus: PaymentStatus.Unpaid,
            createdAtUtc: DateTime.UtcNow.AddMinutes(-16),
            restaurantIsOpen: true,
            productIsAvailable: true);

        var service = CreateOrderService(database);

        var result = await service.RetryVnPayPaymentAsync(database.CustomerId, database.OrderId);

        Assert.False(result.IsSuccess);
        Assert.Equal("PAYMENT_EXPIRED", result.ErrorCode);
        Assert.Equal(OrderStatus.Cancelled, await database.Context.OrderDetails
            .Where(d => d.OrderId == database.OrderId)
            .Select(d => d.Status)
            .SingleAsync());
    }

    private static OrderService CreateOrderService(
        PaymentDatabase database,
        IRoleRepository? roleRepository = null,
        IPaymentGatewayResolver? paymentGatewayResolver = null,
        IHttpContextAccessor? httpContextAccessor = null,
        IVoucherService? voucherService = null)
    {
        var notificationService = new Mock<INotificationService>();
        notificationService
            .Setup(service => service.CreateNotificationAsync(
                It.IsAny<Guid>(),
                It.IsAny<NotificationRequest>()))
            .ReturnsAsync(Result<NotificationResponse>.Success(new NotificationResponse()));
        var userRepository = new Mock<IUserRepository>();
        userRepository
            .Setup(repository => repository.GetUsersByRoleAsync("admin"))
            .ReturnsAsync(new List<User>());

        return new OrderService(
            new ProductRepository(database.Context),
            new OrderRepository(database.Context),
            Mock.Of<ICartItemRepository>(),
            Mock.Of<IAddressRepository>(),
            new RestaurantRepository(database.Context),
            notificationService.Object,
            userRepository.Object,
            Mock.Of<IShipperRepository>(),
            new OrderStateMachine(),
            roleRepository ?? Mock.Of<IRoleRepository>(),
            Mock.Of<IStaffRepository>(),
            Mock.Of<IShippingEstimationService>(),
            paymentGatewayResolver ?? Mock.Of<IPaymentGatewayResolver>(),
            new WalletService(new WalletRepository(database.Context), new UnitOfWork(database.Context)),
            httpContextAccessor ?? new HttpContextAccessor(),
            new UnitOfWork(database.Context),
            voucherService: voucherService);
    }

    private sealed class PaymentDatabase : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;

        private PaymentDatabase(
            SqliteConnection connection,
            FoodContext context,
            Guid customerId,
            Guid restaurantId,
            Guid orderId)
        {
            _connection = connection;
            Context = context;
            CustomerId = customerId;
            RestaurantId = restaurantId;
            OrderId = orderId;
        }

        public FoodContext Context { get; }
        public Guid CustomerId { get; }
        public Guid RestaurantId { get; }
        public Guid OrderId { get; }

        public static async Task<PaymentDatabase> CreateAsync(
            OrderStatus orderStatus = OrderStatus.Cancelled,
            PaymentStatus paymentStatus = PaymentStatus.Unpaid,
            DateTime? createdAtUtc = null,
            bool restaurantIsOpen = true,
            bool productIsAvailable = true)
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
                .UseSqlite(connection)
                .Options);
            await context.Database.EnsureCreatedAsync();

            var customer = new User
            {
                FullName = "Payment Test",
                Email = $"{Guid.NewGuid():N}@example.test",
                Phone = "0900000000"
            };
            var restaurant = new Restaurant
            {
                Owner = customer,
                Name = "Payment test restaurant",
                Address = "Test address",
                Phone = "0900000000",
                IsOpen = restaurantIsOpen
            };
            var createdAt = createdAtUtc ?? DateTime.UtcNow;
            var category = new Category
            {
                Name = "Cơm",
                Restaurant = restaurant,
                CreatedAt = createdAt
            };
            var product = new Product
            {
                Restaurant = restaurant,
                Category = category,
                Name = "Cơm sườn nướng",
                Price = 80m,
                IsAvailable = productIsAvailable,
                CreatedAt = createdAt
            };
            context.Products.Add(product);
            var order = new Order
            {
                Customer = customer,
                Restaurant = restaurant,
                OrderCode = $"TEST-{Guid.NewGuid():N}",
                ShippingAddress = "Test address",
                ReceiverName = customer.FullName,
                ReceiverPhone = customer.Phone,
                Subtotal = 80m,
                TotalAmount = 80m,
                CreatedAt = createdAt,
                OrderDetail = new OrderDetail
                {
                    Status = orderStatus,
                    PaymentMethod = PaymentMethod.VnPay,
                    PaymentStatus = paymentStatus
                },
                OrderItems = new List<OrderItem>
                {
                    new()
                    {
                        ProductId = product.Id,
                        ProductName = product.Name,
                        Quantity = 1,
                        UnitPrice = 80m
                    }
                }
            };

            context.Orders.Add(order);
            await context.SaveChangesAsync();

            return new PaymentDatabase(connection, context, customer.Id, restaurant.Id, order.Id);
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }
}
