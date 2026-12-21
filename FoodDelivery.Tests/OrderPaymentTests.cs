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

    private sealed class PaymentDatabase : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;

        private PaymentDatabase(SqliteConnection connection, FoodContext context, Guid customerId, Guid orderId)
        {
            _connection = connection;
            Context = context;
            CustomerId = customerId;
            OrderId = orderId;
        }

        public FoodContext Context { get; }
        public Guid CustomerId { get; }
        public Guid OrderId { get; }

        public static async Task<PaymentDatabase> CreateAsync()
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
                Phone = "0900000000"
            };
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
                OrderDetail = new OrderDetail
                {
                    Status = OrderStatus.Cancelled,
                    PaymentMethod = PaymentMethod.VnPay,
                    PaymentStatus = PaymentStatus.Unpaid
                }
            };

            context.Orders.Add(order);
            await context.SaveChangesAsync();

            return new PaymentDatabase(connection, context, customer.Id, order.Id);
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }
}
