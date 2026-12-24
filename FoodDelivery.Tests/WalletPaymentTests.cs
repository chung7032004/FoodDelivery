using FoodDelivery.Common;
using FoodDelivery.Constants;
using FoodDelivery.DTOs.Notification;
using FoodDelivery.DTOs.Order;
using FoodDelivery.DTOs.Shipping;
using FoodDelivery.Entities;
using FoodDelivery.Repositories;
using FoodDelivery.Repositories.Implementations;
using FoodDelivery.Repositories.Implements;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Implementations;
using FoodDelivery.Service.Implements;
using FoodDelivery.Service.Implements.Payment;
using FoodDelivery.Service.Implements.StateMachine;
using FoodDelivery.Service.Implements.Voucher;
using FoodDelivery.Service.Interfaces;
using FoodDelivery.Service.Interfaces.IPayment;
using FoodDelivery.Service.Interfaces.IShipping;
using FoodDelivery.Service.Interfaces.IVoucher;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace FoodDelivery.Tests;

public class WalletPaymentTests
{
    [Fact]
    public async Task DirectOrderWithWallet_DeductsBalanceMarksPaidAndRecordsOrderPaymentTransaction()
    {
        await using var db = await WalletOrderDatabase.CreateAsync(initialBalance: 200_000m);
        var service = db.CreateOrderService();

        var result = await service.CreateDirectOrderAsync(db.CustomerId, new DirectOrderRequestDto
        {
            AddressId = db.AddressId,
            ShippingService = "Standard",
            PaymentMethod = PaymentMethod.Wallet,
            Items = new List<DirectOrderItemRequestDto>
            {
                new() { ProductId = db.ProductId, Quantity = 2 }
            }
        });

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Data);
        Assert.Equal(115_000m, result.Data!.TotalAmount); // 2 * 50,000 + 15,000 ship
        Assert.Null(result.Data.PaymentUrl);

        var orderDetail = await db.Context.OrderDetails
            .AsNoTracking()
            .SingleAsync(od => od.OrderId == result.Data.OrderId);
        Assert.Equal(PaymentMethod.Wallet, orderDetail.PaymentMethod);
        Assert.Equal(PaymentStatus.Paid, orderDetail.PaymentStatus);

        var balance = await db.WalletService.GetBalanceAsync(db.CustomerId);
        Assert.Equal(85_000m, balance.Data!.Balance);

        var tx = await db.Context.WalletTransactions.AsNoTracking().SingleAsync();
        Assert.Equal(WalletTransactionType.OrderPayment, tx.Type);
        Assert.Equal(115_000m, tx.Amount);
        Assert.Equal(85_000m, tx.BalanceAfter);
        Assert.Equal(result.Data.OrderId, tx.OrderId);
    }

    [Fact]
    public async Task DirectOrderWithWallet_InsufficientBalance_Returns409AndRollsBackOrderAndVoucher()
    {
        await using var db = await WalletOrderDatabase.CreateAsync(initialBalance: 50_000m);
        var voucher = new Voucher
        {
            Code = "WALLET10K",
            Title = "Giảm 10k",
            Scope = VoucherScope.Platform,
            DiscountType = VoucherDiscountType.FixedAmount,
            DiscountValue = 10_000m,
            MinOrderAmount = 50_000m,
            StartAt = DateTime.UtcNow.AddHours(-1),
            EndAt = DateTime.UtcNow.AddDays(1),
            UsageLimit = 10,
            UsedCount = 0,
            UsageLimitPerUser = 1,
            IsActive = true,
            CreatedByUserId = db.CustomerId
        };
        db.Context.Vouchers.Add(voucher);
        await db.Context.SaveChangesAsync();

        var service = db.CreateOrderService(includeVoucherService: true);

        // Total = 100,000 - 10,000 + 15,000 = 105,000 > 50,000 balance
        var result = await service.CreateDirectOrderAsync(db.CustomerId, new DirectOrderRequestDto
        {
            AddressId = db.AddressId,
            ShippingService = "Standard",
            PaymentMethod = PaymentMethod.Wallet,
            VoucherCode = "WALLET10K",
            Items = new List<DirectOrderItemRequestDto>
            {
                new() { ProductId = db.ProductId, Quantity = 2 }
            }
        });

        Assert.False(result.IsSuccess);
        Assert.Equal("INSUFFICIENT_WALLET_BALANCE", result.ErrorCode);
        Assert.Equal(409, result.StatusCode);

        // Ensure complete rollback of order, wallet balance, transactions, and voucher usage
        Assert.Empty(await db.Context.Orders.AsNoTracking().ToListAsync());
        Assert.Empty(await db.Context.WalletTransactions.AsNoTracking().ToListAsync());
        var remainingBalance = await db.WalletService.GetBalanceAsync(db.CustomerId);
        Assert.Equal(50_000m, remainingBalance.Data!.Balance);
        var updatedVoucher = await db.Context.Vouchers.AsNoTracking().SingleAsync(v => v.Id == voucher.Id);
        Assert.Equal(0, updatedVoucher.UsedCount);
    }

    [Fact]
    public async Task CancelWalletPaidOrder_AutomaticallyRefundsFullAmountBackToWallet()
    {
        await using var db = await WalletOrderDatabase.CreateAsync(initialBalance: 150_000m);
        var service = db.CreateOrderService();

        var created = await service.CreateDirectOrderAsync(db.CustomerId, new DirectOrderRequestDto
        {
            AddressId = db.AddressId,
            ShippingService = "Standard",
            PaymentMethod = PaymentMethod.Wallet,
            Items = new List<DirectOrderItemRequestDto>
            {
                new() { ProductId = db.ProductId, Quantity = 2 }
            }
        });

        Assert.True(created.IsSuccess);
        Assert.Equal(35_000m, (await db.WalletService.GetBalanceAsync(db.CustomerId)).Data!.Balance);

        var cancelled = await service.CancelOrderByCustomerAsync(
            db.CustomerId,
            created.Data!.OrderId,
            new CancelOrderRequestDto { Reason = "Đổi ý" });

        Assert.True(cancelled.IsSuccess);

        var orderDetail = await db.Context.OrderDetails
            .AsNoTracking()
            .SingleAsync(od => od.OrderId == created.Data.OrderId);
        Assert.Equal(OrderStatus.Cancelled, orderDetail.Status);
        Assert.Equal(PaymentStatus.Refunded, orderDetail.PaymentStatus);

        var balanceAfterCancel = await db.WalletService.GetBalanceAsync(db.CustomerId);
        Assert.Equal(150_000m, balanceAfterCancel.Data!.Balance);

        var transactions = await db.Context.WalletTransactions
            .AsNoTracking()
            .OrderBy(t => t.CreatedAt)
            .ToListAsync();
        Assert.Equal(2, transactions.Count);
        Assert.Equal(WalletTransactionType.OrderPayment, transactions[0].Type);
        Assert.Equal(WalletTransactionType.OrderRefund, transactions[1].Type);
    }

    private sealed class WalletOrderDatabase : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;

        private WalletOrderDatabase(
            SqliteConnection connection,
            FoodContext context,
            Guid customerId,
            Guid addressId,
            Guid productId)
        {
            _connection = connection;
            Context = context;
            CustomerId = customerId;
            AddressId = addressId;
            ProductId = productId;
            WalletService = new WalletService(new WalletRepository(context), new UnitOfWork(context));
        }

        public FoodContext Context { get; }
        public Guid CustomerId { get; }
        public Guid AddressId { get; }
        public Guid ProductId { get; }
        public WalletService WalletService { get; }

        public OrderService CreateOrderService(bool includeVoucherService = false)
        {
            var notificationService = new Mock<INotificationService>();
            notificationService
                .Setup(s => s.CreateNotificationAsync(It.IsAny<Guid>(), It.IsAny<NotificationRequest>()))
                .ReturnsAsync(Result<NotificationResponse>.Success(new NotificationResponse()));

            var userRepository = new Mock<IUserRepository>();
            userRepository
                .Setup(r => r.GetUsersByRoleAsync("admin"))
                .ReturnsAsync(new List<User>());

            var shippingEstimation = new Mock<IShippingEstimationService>();
            shippingEstimation
                .Setup(s => s.EstimateAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<decimal>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<ShippingFeeResult>.Success(
                    new ShippingFeeResult(15_000m, new RouteInfo(2.0, 12, "Test"))));

            var resolver = new PaymentGatewayResolver(new IPaymentGateway[]
            {
                new CashPaymentGateway(),
                new WalletPaymentGateway(WalletService)
            });

            IVoucherService? voucherService = null;
            if (includeVoucherService)
            {
                var discountResolver = new VoucherDiscountResolver(new IVoucherDiscountStrategy[]
                {
                    new PercentageDiscountStrategy(),
                    new FixedAmountDiscountStrategy(),
                    new FreeShipDiscountStrategy()
                });
                voucherService = new VoucherService(
                    new VoucherRepository(Context),
                    new RestaurantRepository(Context),
                    discountResolver,
                    new UnitOfWork(Context));
            }

            return new OrderService(
                new ProductRepository(Context),
                new OrderRepository(Context),
                Mock.Of<ICartItemRepository>(),
                new AddressRepository(Context),
                new RestaurantRepository(Context),
                notificationService.Object,
                userRepository.Object,
                Mock.Of<IShipperRepository>(),
                new OrderStateMachine(),
                new RoleRepository(Context),
                Mock.Of<IStaffRepository>(),
                shippingEstimation.Object,
                resolver,
                WalletService,
                new HttpContextAccessor { HttpContext = new DefaultHttpContext() },
                new UnitOfWork(Context),
                voucherService: voucherService);
        }

        public static async Task<WalletOrderDatabase> CreateAsync(decimal initialBalance)
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
                .UseSqlite(connection)
                .Options);
            await context.Database.EnsureCreatedAsync();

            var now = DateTime.UtcNow;
            var customer = new User
            {
                FullName = "Wallet Customer",
                Email = $"wallet-{Guid.NewGuid():N}@example.test",
                Phone = "0908888888"
            };
            var owner = new User
            {
                FullName = "Owner",
                Email = $"owner-{Guid.NewGuid():N}@example.test",
                Phone = "0907777777"
            };
            var wallet = new Wallet
            {
                User = customer,
                Balance = initialBalance,
                RowVersion = 0
            };
            var address = new Address
            {
                User = customer,
                Label = "Nhà",
                FullAddress = "123 Lê Lợi",
                ReceiverName = customer.FullName,
                PhoneNumber = customer.Phone,
                Latitude = 10.7769,
                Longitude = 106.7009,
                IsDefault = true
            };
            var restaurant = new Restaurant
            {
                Owner = owner,
                Name = "Quán Test Ví",
                Address = "10 Hai Bà Trưng",
                Phone = "0906666666",
                ApplicationStatus = RestaurantApplicationStatus.Approved,
                IsOpen = true,
                Latitude = 10.7780,
                Longitude = 106.7015
            };
            var category = new Category { Name = "Cơm", Restaurant = restaurant, CreatedAt = now };
            var product = new Product
            {
                Id = Guid.NewGuid(),
                Name = "Cơm sườn",
                Price = 50_000m,
                IsAvailable = true,
                Category = category,
                Restaurant = restaurant
            };

            context.Users.AddRange(customer, owner);
            context.UserRoles.Add(new UserRole { User = customer, RoleId = RoleIds.Customer });
            context.Wallets.Add(wallet);
            context.Addresses.Add(address);
            context.Restaurants.Add(restaurant);
            context.Categories.Add(category);
            context.Products.Add(product);
            await context.SaveChangesAsync();

            return new WalletOrderDatabase(connection, context, customer.Id, address.Id, product.Id);
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }
}
