using FoodDelivery.Common;
using FoodDelivery.Constants;
using FoodDelivery.DTOs.Notification;
using FoodDelivery.DTOs.Order;
using FoodDelivery.DTOs.Shipping;
using FoodDelivery.DTOs.Voucher;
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
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace FoodDelivery.Tests;

public class DirectOrderTests
{
    [Fact]
    public async Task CreateDirectOrder_WithMultipleItemsAndDuplicates_MergesQuantitiesAndLeavesCartUntouched()
    {
        await using var db = await DirectOrderDatabase.CreateAsync();
        var cartItemRepo = new Mock<ICartItemRepository>();
        var service = db.CreateService(cartItemRepo: cartItemRepo.Object);

        var result = await service.CreateDirectOrderAsync(db.CustomerId, new DirectOrderRequestDto
        {
            AddressId = db.CustomerAddressId,
            ShippingService = "Standard",
            PaymentMethod = PaymentMethod.Cash,
            Note = "Ít hành",
            Items = new List<DirectOrderItemRequestDto>
            {
                new() { ProductId = db.ComSuonId, Quantity = 1 },
                new() { ProductId = db.TraDaoId, Quantity = 1 },
                new() { ProductId = db.ComSuonId, Quantity = 2 }
            }
        });

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Data);
        Assert.Equal(175_000m, result.Data!.Subtotal); // 3 * 50,000 + 1 * 25,000
        Assert.Equal(15_000m, result.Data.ShippingFee);
        Assert.Equal(190_000m, result.Data.TotalAmount);
        Assert.Null(result.Data.PaymentUrl);

        var savedOrder = await db.Context.Orders
            .Include(o => o.OrderItems)
            .SingleAsync(o => o.Id == result.Data.OrderId);

        Assert.Equal(2, savedOrder.OrderItems.Count);
        var comSuonItem = savedOrder.OrderItems.Single(i => i.ProductId == db.ComSuonId);
        Assert.Equal(3, comSuonItem.Quantity);
        Assert.Equal("https://cdn.test/com-suon-main.jpg", comSuonItem.ProductImage);
        Assert.Equal(30_000m, comSuonItem.UnitCostSnapshot);

        cartItemRepo.Verify(r => r.DeleteRangeAsync(It.IsAny<IEnumerable<CartItem>>()), Times.Never);
    }

    [Fact]
    public async Task CreateDirectOrder_WithVnPayAndVoucher_AppliesDiscountAndReturnsPaymentUrl()
    {
        await using var db = await DirectOrderDatabase.CreateAsync();
        var voucher = new Voucher
        {
            Code = "GIAM20K",
            Title = "Giảm 20k",
            Scope = VoucherScope.Platform,
            DiscountType = VoucherDiscountType.FixedAmount,
            DiscountValue = 20_000m,
            StartAt = DateTime.UtcNow.AddHours(-1),
            EndAt = DateTime.UtcNow.AddDays(1),
            UsageLimit = 100,
            UsageLimitPerUser = 1,
            IsActive = true,
            CreatedByUserId = db.CustomerId
        };
        db.Context.Vouchers.Add(voucher);
        await db.Context.SaveChangesAsync();

        var voucherService = new Mock<IVoucherService>();
        voucherService
            .Setup(v => v.ReserveAndApplyForOrderAsync(
                db.CustomerId,
                It.IsAny<Guid>(),
                "GIAM20K",
                db.Restaurant1Id,
                125_000m,
                15_000m,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<AppliedVoucherResult>.Success(
                new AppliedVoucherResult(voucher.Id, "GIAM20K", 20_000m, 5_000m)));

        var service = db.CreateService(
            voucherService: voucherService.Object,
            vnPayUrl: "https://sandbox.vnpayment.vn/pay?order=123");

        var result = await service.CreateDirectOrderAsync(db.CustomerId, new DirectOrderRequestDto
        {
            AddressId = db.CustomerAddressId,
            ShippingService = "Express",
            PaymentMethod = PaymentMethod.VnPay,
            VoucherCode = "GIAM20K",
            Items = new List<DirectOrderItemRequestDto>
            {
                new() { ProductId = db.ComSuonId, Quantity = 2 },
                new() { ProductId = db.TraDaoId, Quantity = 1 }
            }
        });

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Data);
        Assert.Equal("GIAM20K", result.Data!.VoucherCode);
        Assert.Equal(20_000m, result.Data.FoodDiscountAmount);
        Assert.Equal(5_000m, result.Data.ShippingDiscountAmount);
        Assert.Equal(115_000m, result.Data.TotalAmount); // (125k - 20k) + (15k - 5k)
        Assert.Equal("https://sandbox.vnpayment.vn/pay?order=123", result.Data.PaymentUrl);
    }

    [Fact]
    public async Task CreateDirectOrder_RejectsMixedRestaurants()
    {
        await using var db = await DirectOrderDatabase.CreateAsync();
        var service = db.CreateService();

        var result = await service.CreateDirectOrderAsync(db.CustomerId, new DirectOrderRequestDto
        {
            AddressId = db.CustomerAddressId,
            Items = new List<DirectOrderItemRequestDto>
            {
                new() { ProductId = db.ComSuonId, Quantity = 1 },
                new() { ProductId = db.OtherRestaurantProductId, Quantity = 1 }
            }
        });

        Assert.False(result.IsSuccess);
        Assert.Equal("MIXED_RESTAURANTS", result.ErrorCode);
    }

    [Fact]
    public async Task CreateDirectOrder_RejectsUnavailableProduct()
    {
        await using var db = await DirectOrderDatabase.CreateAsync();
        var service = db.CreateService();

        var result = await service.CreateDirectOrderAsync(db.CustomerId, new DirectOrderRequestDto
        {
            AddressId = db.CustomerAddressId,
            Items = new List<DirectOrderItemRequestDto>
            {
                new() { ProductId = db.UnavailableProductId, Quantity = 1 }
            }
        });

        Assert.False(result.IsSuccess);
        Assert.Equal("PRODUCT_UNAVAILABLE", result.ErrorCode);
    }

    [Fact]
    public async Task CreateDirectOrder_RejectsForeignAddress()
    {
        await using var db = await DirectOrderDatabase.CreateAsync();
        var service = db.CreateService();

        var result = await service.CreateDirectOrderAsync(db.CustomerId, new DirectOrderRequestDto
        {
            AddressId = db.OtherUserAddressId,
            Items = new List<DirectOrderItemRequestDto>
            {
                new() { ProductId = db.ComSuonId, Quantity = 1 }
            }
        });

        Assert.False(result.IsSuccess);
        Assert.Equal("FORBIDDEN", result.ErrorCode);
        Assert.Equal(403, result.StatusCode);
    }

    [Fact]
    public async Task CreateDirectOrder_RejectsClosedRestaurantAndEmptyItems()
    {
        await using var db = await DirectOrderDatabase.CreateAsync();
        var service = db.CreateService();

        var emptyResult = await service.CreateDirectOrderAsync(db.CustomerId, new DirectOrderRequestDto
        {
            AddressId = db.CustomerAddressId,
            Items = new List<DirectOrderItemRequestDto>()
        });
        Assert.False(emptyResult.IsSuccess);
        Assert.Equal("ORDER_ITEMS_REQUIRED", emptyResult.ErrorCode);

        var closedResult = await service.CreateDirectOrderAsync(db.CustomerId, new DirectOrderRequestDto
        {
            AddressId = db.CustomerAddressId,
            Items = new List<DirectOrderItemRequestDto>
            {
                new() { ProductId = db.ClosedRestaurantProductId, Quantity = 1 }
            }
        });
        Assert.False(closedResult.IsSuccess);
        Assert.Equal("RESTAURANT_CLOSE", closedResult.ErrorCode);
    }

    private sealed class DirectOrderDatabase : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;

        private DirectOrderDatabase(
            SqliteConnection connection,
            FoodContext context,
            Guid customerId,
            Guid customerAddressId,
            Guid otherUserAddressId,
            Guid restaurant1Id,
            Guid comSuonId,
            Guid traDaoId,
            Guid unavailableProductId,
            Guid otherRestaurantProductId,
            Guid closedRestaurantProductId)
        {
            _connection = connection;
            Context = context;
            CustomerId = customerId;
            CustomerAddressId = customerAddressId;
            OtherUserAddressId = otherUserAddressId;
            Restaurant1Id = restaurant1Id;
            ComSuonId = comSuonId;
            TraDaoId = traDaoId;
            UnavailableProductId = unavailableProductId;
            OtherRestaurantProductId = otherRestaurantProductId;
            ClosedRestaurantProductId = closedRestaurantProductId;
        }

        public FoodContext Context { get; }
        public Guid CustomerId { get; }
        public Guid CustomerAddressId { get; }
        public Guid OtherUserAddressId { get; }
        public Guid Restaurant1Id { get; }
        public Guid ComSuonId { get; }
        public Guid TraDaoId { get; }
        public Guid UnavailableProductId { get; }
        public Guid OtherRestaurantProductId { get; }
        public Guid ClosedRestaurantProductId { get; }

        public OrderService CreateService(
            ICartItemRepository? cartItemRepo = null,
            IVoucherService? voucherService = null,
            string? vnPayUrl = null)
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
                    new ShippingFeeResult(15_000m, new RouteInfo(2.5, 12, "Test"))));

            var cashGateway = new Mock<IPaymentGateway>();
            cashGateway
                .Setup(g => g.ExecuteAsync(It.IsAny<Order>(), It.IsAny<HttpContext?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<PaymentExecutionResult>.Success(new PaymentExecutionResult(PaymentStatus.Unpaid, null)));

            var vnPayGateway = new Mock<IPaymentGateway>();
            vnPayGateway
                .Setup(g => g.ExecuteAsync(It.IsAny<Order>(), It.IsAny<HttpContext?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<PaymentExecutionResult>.Success(new PaymentExecutionResult(PaymentStatus.Unpaid, vnPayUrl)));

            var gatewayResolver = new Mock<IPaymentGatewayResolver>();
            gatewayResolver.Setup(r => r.IsSupported(It.IsAny<PaymentMethod>())).Returns(true);
            gatewayResolver.Setup(r => r.GetGateway(PaymentMethod.Cash)).Returns(cashGateway.Object);
            gatewayResolver.Setup(r => r.GetGateway(PaymentMethod.VnPay)).Returns(vnPayGateway.Object);

            var httpContextAccessor = new HttpContextAccessor
            {
                HttpContext = new DefaultHttpContext()
            };

            return new OrderService(
                new ProductRepository(Context),
                new OrderRepository(Context),
                cartItemRepo ?? Mock.Of<ICartItemRepository>(),
                new AddressRepository(Context),
                new RestaurantRepository(Context),
                notificationService.Object,
                userRepository.Object,
                Mock.Of<IShipperRepository>(),
                new OrderStateMachine(),
                Mock.Of<IRoleRepository>(),
                Mock.Of<IStaffRepository>(),
                shippingEstimation.Object,
                gatewayResolver.Object,
                new WalletService(new WalletRepository(Context), new UnitOfWork(Context)),
                httpContextAccessor,
                new UnitOfWork(Context),
                voucherService: voucherService);
        }

        public static async Task<DirectOrderDatabase> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
                .UseSqlite(connection)
                .Options);
            await context.Database.EnsureCreatedAsync();

            var customer = new User
            {
                FullName = "Direct Customer",
                Email = $"direct-{Guid.NewGuid():N}@example.test",
                Phone = "0901111111"
            };
            var otherUser = new User
            {
                FullName = "Other Customer",
                Email = $"other-{Guid.NewGuid():N}@example.test",
                Phone = "0902222222"
            };
            var owner = new User
            {
                FullName = "Restaurant Owner",
                Email = $"owner-{Guid.NewGuid():N}@example.test",
                Phone = "0903333333"
            };

            var customerAddress = new Address
            {
                User = customer,
                Label = "Nhà riêng",
                FullAddress = "123 Lê Lợi, Q1",
                ReceiverName = customer.FullName,
                PhoneNumber = customer.Phone,
                Latitude = 10.7769,
                Longitude = 106.7009,
                IsDefault = true
            };
            var otherUserAddress = new Address
            {
                User = otherUser,
                Label = "Công ty",
                FullAddress = "456 Nguyễn Huệ, Q1",
                ReceiverName = otherUser.FullName,
                PhoneNumber = otherUser.Phone,
                Latitude = 10.7740,
                Longitude = 106.7030,
                IsDefault = true
            };

            var restaurant1 = new Restaurant
            {
                Owner = owner,
                Name = "Quán Cơm Tấm Ngon",
                Address = "10 Hai Bà Trưng",
                Phone = "0904444444",
                ApplicationStatus = RestaurantApplicationStatus.Approved,
                IsOpen = true,
                Latitude = 10.7800,
                Longitude = 106.7020
            };
            var restaurant2 = new Restaurant
            {
                Owner = owner,
                Name = "Quán Phở Bắc",
                Address = "20 Pasteur",
                Phone = "0905555555",
                ApplicationStatus = RestaurantApplicationStatus.Approved,
                IsOpen = true,
                Latitude = 10.7810,
                Longitude = 106.7010
            };
            var closedRestaurant = new Restaurant
            {
                Owner = owner,
                Name = "Quán Đang Đóng",
                Address = "30 Đồng Khởi",
                Phone = "0906666666",
                ApplicationStatus = RestaurantApplicationStatus.Approved,
                IsOpen = false,
                ClosingMessage = "Quán nghỉ trưa"
            };

            var now = DateTime.UtcNow;
            var cat1 = new Category { Name = "Cơm", Restaurant = restaurant1, CreatedAt = now };
            var cat2 = new Category { Name = "Phở", Restaurant = restaurant2, CreatedAt = now };
            var cat3 = new Category { Name = "Khác", Restaurant = closedRestaurant, CreatedAt = now };

            var comSuon = new Product
            {
                Id = Guid.NewGuid(),
                Name = "Cơm sườn bì chả",
                Price = 50_000m,
                CostPrice = 30_000m,
                IsAvailable = true,
                Category = cat1,
                Restaurant = restaurant1,
                ProductImages = new List<ProductImage>
                {
                    new() { ImageUrl = "https://cdn.test/com-suon-sub.jpg", IsMain = false, DisplayOrder = 1 },
                    new() { ImageUrl = "https://cdn.test/com-suon-main.jpg", IsMain = true, DisplayOrder = 2 }
                }
            };
            var traDao = new Product
            {
                Id = Guid.NewGuid(),
                Name = "Trà đào cam sả",
                Price = 25_000m,
                CostPrice = 10_000m,
                IsAvailable = true,
                Category = cat1,
                Restaurant = restaurant1
            };
            var unavailableProduct = new Product
            {
                Id = Guid.NewGuid(),
                Name = "Sườn nướng đặc biệt",
                Price = 70_000m,
                IsAvailable = false,
                Category = cat1,
                Restaurant = restaurant1
            };
            var otherRestaurantProduct = new Product
            {
                Id = Guid.NewGuid(),
                Name = "Phở bò tái",
                Price = 55_000m,
                IsAvailable = true,
                Category = cat2,
                Restaurant = restaurant2
            };
            var closedRestaurantProduct = new Product
            {
                Id = Guid.NewGuid(),
                Name = "Bún chả",
                Price = 45_000m,
                IsAvailable = true,
                Category = cat3,
                Restaurant = closedRestaurant
            };

            context.Users.AddRange(customer, otherUser, owner);
            context.Addresses.AddRange(customerAddress, otherUserAddress);
            context.Restaurants.AddRange(restaurant1, restaurant2, closedRestaurant);
            context.Categories.AddRange(cat1, cat2, cat3);
            context.Products.AddRange(
                comSuon,
                traDao,
                unavailableProduct,
                otherRestaurantProduct,
                closedRestaurantProduct);
            await context.SaveChangesAsync();

            return new DirectOrderDatabase(
                connection,
                context,
                customer.Id,
                customerAddress.Id,
                otherUserAddress.Id,
                restaurant1.Id,
                comSuon.Id,
                traDao.Id,
                unavailableProduct.Id,
                otherRestaurantProduct.Id,
                closedRestaurantProduct.Id);
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }
}
