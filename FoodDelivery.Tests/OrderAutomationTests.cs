using FoodDelivery.Common;
using FoodDelivery.Common.Options;
using FoodDelivery.DTOs.Notification;
using FoodDelivery.DTOs.Tracking;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Implementations;
using FoodDelivery.Repositories.Implements;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Implements;
using FoodDelivery.Service.Implements.Shipping;
using FoodDelivery.Service.Implements.Voucher;
using FoodDelivery.Service.Interfaces;
using FoodDelivery.Service.Interfaces.IVoucher;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace FoodDelivery.Tests;

public class OrderAutomationTests
{
    [Fact]
    public async Task CancelExpiredUnpaidVnPayOrdersCancelsOnlyExpiredUnpaidVnPayAndReleasesVoucher()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
            .UseSqlite(connection)
            .Options);
        await context.Database.EnsureCreatedAsync();

        var now = DateTime.UtcNow;
        var owner = CreateUser("owner");
        var customer = CreateUser("customer");
        var restaurant = CreateRestaurant(owner);
        var voucher = new Voucher
        {
            Code = "VNPAYTEST",
            Title = "Giảm 10k",
            Scope = VoucherScope.Platform,
            DiscountType = VoucherDiscountType.FixedAmount,
            DiscountValue = 10_000m,
            StartAt = now.AddHours(-2),
            EndAt = now.AddDays(1),
            UsageLimit = 10,
            UsedCount = 1,
            UsageLimitPerUser = 1,
            IsActive = true,
            CreatedByUser = owner,
            CreatedByUserId = owner.Id
        };

        var expiredUnpaidVnPay = CreateOrder(customer, restaurant, "FD-EXP-VNPAY", now.AddMinutes(-20),
            OrderStatus.Pending, PaymentMethod.VnPay, PaymentStatus.Unpaid);
        expiredUnpaidVnPay.Voucher = voucher;
        expiredUnpaidVnPay.VoucherCode = voucher.Code;
        expiredUnpaidVnPay.FoodDiscountAmount = 10_000m;

        var usage = new VoucherUsage
        {
            Voucher = voucher,
            User = customer,
            Order = expiredUnpaidVnPay,
            FoodDiscountAmount = 10_000m,
            Status = VoucherUsageStatus.Applied,
            UsedAt = now.AddMinutes(-20)
        };

        var freshUnpaidVnPay = CreateOrder(customer, restaurant, "FD-FRESH-VNPAY", now.AddMinutes(-5),
            OrderStatus.Pending, PaymentMethod.VnPay, PaymentStatus.Unpaid);
        var paidVnPay = CreateOrder(customer, restaurant, "FD-PAID-VNPAY", now.AddMinutes(-30),
            OrderStatus.Pending, PaymentMethod.VnPay, PaymentStatus.Paid);
        var expiredCod = CreateOrder(customer, restaurant, "FD-EXP-COD", now.AddMinutes(-30),
            OrderStatus.Pending, PaymentMethod.Cash, PaymentStatus.Unpaid);

        context.Users.AddRange(owner, customer);
        context.Restaurants.Add(restaurant);
        context.Vouchers.Add(voucher);
        context.Orders.AddRange(expiredUnpaidVnPay, freshUnpaidVnPay, paidVnPay, expiredCod);
        context.VoucherUsages.Add(usage);
        await context.SaveChangesAsync();

        var (service, _) = CreateAutomationService(context);
        var cancelledCount = await service.CancelExpiredUnpaidVnPayOrdersAsync(now);

        Assert.Equal(1, cancelledCount);

        var statuses = await context.OrderDetails.AsNoTracking()
            .ToDictionaryAsync(od => od.OrderId, od => od.Status);
        Assert.Equal(OrderStatus.Cancelled, statuses[expiredUnpaidVnPay.Id]);
        Assert.Equal(OrderStatus.Pending, statuses[freshUnpaidVnPay.Id]);
        Assert.Equal(OrderStatus.Pending, statuses[paidVnPay.Id]);
        Assert.Equal(OrderStatus.Pending, statuses[expiredCod.Id]);

        var updatedVoucher = await context.Vouchers.AsNoTracking().SingleAsync(v => v.Id == voucher.Id);
        Assert.Equal(0, updatedVoucher.UsedCount);
        var updatedUsage = await context.VoucherUsages.AsNoTracking().SingleAsync(u => u.OrderId == expiredUnpaidVnPay.Id);
        Assert.Equal(VoucherUsageStatus.Released, updatedUsage.Status);
    }

    [Fact]
    public async Task NearestShipperStrategySelectsClosestShipperByGpsCoordinates()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
            .UseSqlite(connection)
            .Options);
        await context.Database.EnsureCreatedAsync();

        var owner = CreateUser("owner");
        var customer = CreateUser("customer");
        var farUser = CreateUser("shipper-far");
        var nearUser = CreateUser("shipper-near");
        var noGpsUser = CreateUser("shipper-nogps");

        // Restaurant at (16.0600, 108.2100)
        var restaurant = CreateRestaurant(owner);
        var shipperFar = new Shipper
        {
            User = farUser,
            UserId = farUser.Id,
            Status = ShipperStatus.Approved,
            IsActive = true,
            IsAvailable = true,
            TotalDeliveredOrders = 0, // fewer orders, but ~10km away
            CurrentLatitude = 16.1500,
            CurrentLongitude = 108.2100,
            VehicleType = "Xe máy",
            VehiclePlate = "43A-00001"
        };
        var shipperNear = new Shipper
        {
            User = nearUser,
            UserId = nearUser.Id,
            Status = ShipperStatus.Approved,
            IsActive = true,
            IsAvailable = true,
            TotalDeliveredOrders = 20, // more orders, but ~0.5km away!
            CurrentLatitude = 16.0630,
            CurrentLongitude = 108.2120,
            VehicleType = "Xe máy",
            VehiclePlate = "43A-00002"
        };
        var shipperNoGps = new Shipper
        {
            User = noGpsUser,
            UserId = noGpsUser.Id,
            Status = ShipperStatus.Approved,
            IsActive = true,
            IsAvailable = true,
            TotalDeliveredOrders = 0,
            VehicleType = "Xe máy",
            VehiclePlate = "43A-00003"
        };

        var order = CreateOrder(customer, restaurant, "FD-NEAR-01", DateTime.UtcNow,
            OrderStatus.Confirmed, PaymentMethod.Cash, PaymentStatus.Unpaid);

        context.Users.AddRange(owner, customer, farUser, nearUser, noGpsUser);
        context.Restaurants.Add(restaurant);
        context.Shippers.AddRange(shipperFar, shipperNear, shipperNoGps);
        context.Orders.Add(order);
        await context.SaveChangesAsync();

        var strategy = new NearestShipperStrategy(new ShipperRepository(context));
        var chosenShipperId = await strategy.FindShipperAsync(order.Id, restaurant.Id);

        Assert.Equal(shipperNear.Id, chosenShipperId);
    }

    [Fact]
    public async Task OfferFlowSendsToNearestRollsOverOnRejectAndTimeoutAndAssignsOnAccept()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
            .UseSqlite(connection)
            .Options);
        await context.Database.EnsureCreatedAsync();

        var now = DateTime.UtcNow;
        var owner = CreateUser("owner");
        var customer = CreateUser("customer");
        var nearUser = CreateUser("near");
        var farUser = CreateUser("far");
        var fallbackUser = CreateUser("fallback");
        var restaurant = CreateRestaurant(owner);

        var shipperNear = new Shipper
        {
            User = nearUser,
            UserId = nearUser.Id,
            Status = ShipperStatus.Approved,
            IsActive = true,
            IsAvailable = true,
            CurrentLatitude = 16.0610,
            CurrentLongitude = 108.2110,
            VehicleType = "Xe máy",
            VehiclePlate = "43A-11111"
        };
        var shipperFar = new Shipper
        {
            User = farUser,
            UserId = farUser.Id,
            Status = ShipperStatus.Approved,
            IsActive = true,
            IsAvailable = true,
            CurrentLatitude = 16.1200,
            CurrentLongitude = 108.2100,
            VehicleType = "Xe máy",
            VehiclePlate = "43A-22222"
        };
        var shipperFallback = new Shipper
        {
            User = fallbackUser,
            UserId = fallbackUser.Id,
            Status = ShipperStatus.Approved,
            IsActive = true,
            IsAvailable = true,
            VehicleType = "Xe máy",
            VehiclePlate = "43A-33333"
        };

        var order = CreateOrder(customer, restaurant, "FD-OFFER-01", now.AddMinutes(-2),
            OrderStatus.Confirmed, PaymentMethod.Cash, PaymentStatus.Unpaid);
        order.OrderDetail.DispatchStatus = DispatchStatus.Searching;
        order.OrderDetail.DispatchStartedAt = now.AddSeconds(-30);

        context.Users.AddRange(owner, customer, nearUser, farUser, fallbackUser);
        context.Restaurants.Add(restaurant);
        context.Shippers.AddRange(shipperNear, shipperFar, shipperFallback);
        context.Orders.Add(order);
        await context.SaveChangesAsync();

        var (service, clientProxy) = CreateAutomationService(context);

        // 1. Background cycle offers to nearest shipper (shipperNear)
        var (offersSent, rolledOver, timedOut) = await service.ProcessSearchingOrdersAsync(now);
        Assert.Equal(1, offersSent);
        Assert.Equal(0, rolledOver);
        Assert.Equal(0, timedOut);

        var detailAfterOffer1 = await context.OrderDetails.AsNoTracking().SingleAsync(od => od.OrderId == order.Id);
        Assert.Equal(shipperNear.Id, detailAfterOffer1.OfferedToShipperId);
        Assert.Null(detailAfterOffer1.ShipperId);
        Assert.NotNull(detailAfterOffer1.OfferExpiresAt);

        // 2. shipperNear rejects -> immediately rolls over to shipperFar!
        var rejectResult = await service.RejectOfferAsync(order.Id, nearUser.Id, "Quá xa");
        Assert.True(rejectResult.IsSuccess);

        var detailAfterReject = await context.OrderDetails.AsNoTracking().SingleAsync(od => od.OrderId == order.Id);
        Assert.Equal(shipperFar.Id, detailAfterReject.OfferedToShipperId);
        Assert.Single(await context.OrderDispatchRejections.AsNoTracking().Where(r => r.OrderId == order.Id && r.ShipperId == shipperNear.Id).ToListAsync());

        // 3. shipperFar ignores offer past 30s -> expires and rolls over to shipperFallback!
        var afterExpiry = detailAfterReject.OfferExpiresAt!.Value.AddSeconds(5);
        var (offersSent2, rolledOver2, _) = await service.ProcessSearchingOrdersAsync(afterExpiry);
        Assert.Equal(1, offersSent2);
        Assert.Equal(1, rolledOver2);

        var detailAfterTimeout = await context.OrderDetails.AsNoTracking().SingleAsync(od => od.OrderId == order.Id);
        Assert.Equal(shipperFallback.Id, detailAfterTimeout.OfferedToShipperId);
        Assert.True(await context.OrderDispatchRejections.AsNoTracking().AnyAsync(r => r.ShipperId == shipperFar.Id && r.IsTimeout));

        // 4. shipperFallback accepts -> assigned cleanly!
        // Refresh expiration to future relative to UtcNow since AcceptOfferAsync checks DateTime.UtcNow
        await context.OrderDetails
            .Where(od => od.OrderId == order.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(od => od.OfferExpiresAt, DateTime.UtcNow.AddSeconds(25)));
        context.ChangeTracker.Clear();

        var acceptResult = await service.AcceptOfferAsync(order.Id, fallbackUser.Id);
        Assert.True(acceptResult.IsSuccess);

        var finalDetail = await context.OrderDetails.AsNoTracking().SingleAsync(od => od.OrderId == order.Id);
        Assert.Equal(DispatchStatus.Assigned, finalDetail.DispatchStatus);
        Assert.Equal(shipperFallback.Id, finalDetail.ShipperId);
        Assert.Null(finalDetail.OfferedToShipperId);
        Assert.Null(finalDetail.OfferExpiresAt);

        // Verify SignalR OfferReceived was sent at least 3 times
        clientProxy.Verify(
            proxy => proxy.SendCoreAsync(
                OrderAutomationService.OrderOfferReceivedEvent,
                It.IsAny<object?[]>(),
                It.IsAny<CancellationToken>()),
            Times.AtLeast(3));
    }

    [Fact]
    public async Task ProcessSearchingOrdersMarksNoDriverFoundWhenTimedOut()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
            .UseSqlite(connection)
            .Options);
        await context.Database.EnsureCreatedAsync();

        var now = DateTime.UtcNow;
        var owner = CreateUser("owner");
        var customer = CreateUser("customer");
        var restaurant = CreateRestaurant(owner);
        var order = CreateOrder(customer, restaurant, "FD-TIMEOUT-01", now.AddMinutes(-30),
            OrderStatus.Confirmed, PaymentMethod.Cash, PaymentStatus.Unpaid);
        order.OrderDetail.DispatchStatus = DispatchStatus.Searching;
        order.OrderDetail.DispatchStartedAt = now.AddMinutes(-25);

        context.Users.AddRange(owner, customer);
        context.Restaurants.Add(restaurant);
        context.Orders.Add(order);
        await context.SaveChangesAsync();

        var (service, _) = CreateAutomationService(context);
        var (offersSent, _, timedOut) = await service.ProcessSearchingOrdersAsync(now);

        Assert.Equal(0, offersSent);
        Assert.Equal(1, timedOut);

        var updatedDetail = await context.OrderDetails.AsNoTracking().SingleAsync(od => od.OrderId == order.Id);
        Assert.Equal(DispatchStatus.NoDriverFound, updatedDetail.DispatchStatus);
        Assert.Null(updatedDetail.ShipperId);
    }

    [Fact]
    public async Task UpdateShipperLocationPersistsCoordinatesAndBroadcastsToOrderTrackingGroup()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
            .UseSqlite(connection)
            .Options);
        await context.Database.EnsureCreatedAsync();

        var owner = CreateUser("owner");
        var customer = CreateUser("customer");
        var shipperUser = CreateUser("shipper");
        var restaurant = CreateRestaurant(owner);
        var shipper = new Shipper
        {
            User = shipperUser,
            UserId = shipperUser.Id,
            Status = ShipperStatus.Approved,
            IsActive = true,
            IsAvailable = true,
            VehicleType = "Xe máy",
            VehiclePlate = "43B1-55555"
        };
        var order = CreateOrder(customer, restaurant, "FD-GPS-01", DateTime.UtcNow,
            OrderStatus.Shipping, PaymentMethod.Cash, PaymentStatus.Unpaid);
        order.OrderDetail.Shipper = shipper;
        order.OrderDetail.DispatchStatus = DispatchStatus.Assigned;
        order.OrderDetail.ShipperAssignedAt = DateTime.UtcNow;

        context.Users.AddRange(owner, customer, shipperUser);
        context.Restaurants.Add(restaurant);
        context.Shippers.Add(shipper);
        context.Orders.Add(order);
        await context.SaveChangesAsync();

        var clientProxy = new Mock<IClientProxy>();
        var clients = new Mock<IHubClients>();
        clients.Setup(c => c.Group(NotificationHub.GetOrderTrackingGroup(order.Id)))
            .Returns(clientProxy.Object);
        var hubContext = new Mock<IHubContext<NotificationHub>>();
        hubContext.Setup(h => h.Clients).Returns(clients.Object);

        var trackingService = new OrderTrackingService(context, hubContext.Object);
        var result = await trackingService.UpdateShipperLocationAsync(
            shipperUser.Id,
            new UpdateShipperLocationDto { Latitude = 16.0544, Longitude = 108.2022 });

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Data);
        Assert.Equal(order.Id, result.Data!.OrderId);
        Assert.Equal(16.0544, result.Data.Latitude);
        Assert.Equal(108.2022, result.Data.Longitude);

        var savedShipper = await context.Shippers.AsNoTracking().SingleAsync(s => s.Id == shipper.Id);
        Assert.Equal(16.0544, savedShipper.CurrentLatitude);
        Assert.Equal(108.2022, savedShipper.CurrentLongitude);
        Assert.NotNull(savedShipper.LastLocationUpdatedAt);

        clientProxy.Verify(
            proxy => proxy.SendCoreAsync(
                OrderTrackingService.ShipperLocationUpdatedEvent,
                It.Is<object?[]>(args => args.Length == 1 && args[0] is OrderLiveLocationEvent),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    private static (OrderAutomationService Service, Mock<IClientProxy> ClientProxy) CreateAutomationService(FoodContext context)
    {
        var shipperRepo = new ShipperRepository(context);
        var restaurantRepo = new RestaurantRepository(context);
        var unitOfWork = new UnitOfWork(context);
        var notificationService = new Mock<INotificationService>();
        notificationService
            .Setup(s => s.CreateNotificationAsync(It.IsAny<Guid>(), It.IsAny<NotificationRequest>()))
            .ReturnsAsync(Result<NotificationResponse>.Success(new NotificationResponse()));
        var userRepo = new Mock<IUserRepository>();
        userRepo.Setup(r => r.GetUsersByRoleAsync("admin")).ReturnsAsync(new List<User>());
        userRepo.Setup(r => r.IsActiveAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var clientProxy = new Mock<IClientProxy>();
        var clients = new Mock<IHubClients>();
        clients.Setup(c => c.Group(It.IsAny<string>())).Returns(clientProxy.Object);
        var hubContext = new Mock<IHubContext<NotificationHub>>();
        hubContext.Setup(h => h.Clients).Returns(clients.Object);

        var voucherService = new VoucherService(
            new VoucherRepository(context),
            restaurantRepo,
            new VoucherDiscountResolver(new IVoucherDiscountStrategy[]
            {
                new PercentageDiscountStrategy(),
                new FixedAmountDiscountStrategy(),
                new FreeShipDiscountStrategy()
            }),
            unitOfWork);

        var service = new OrderAutomationService(
            context,
            new NearestShipperStrategy(shipperRepo),
            shipperRepo,
            restaurantRepo,
            userRepo.Object,
            Mock.Of<IStaffRepository>(),
            notificationService.Object,
            voucherService,
            hubContext.Object,
            unitOfWork,
            Options.Create(new OrderAutomationOptions
            {
                VnPayPaymentTimeoutMinutes = 15,
                OfferStartDelaySeconds = 5,
                OfferTimeoutSeconds = 30,
                DispatchTimeoutMinutes = 20
            }),
            NullLogger<OrderAutomationService>.Instance);

        return (service, clientProxy);
    }

    private static User CreateUser(string name) => new()
    {
        FullName = name,
        Email = $"{name}-{Guid.NewGuid():N}@test.local",
        Phone = "0900000000",
        IsActive = true
    };

    private static Restaurant CreateRestaurant(User owner) => new()
    {
        Owner = owner,
        OwnerId = owner.Id,
        Name = "Quán Test",
        Address = "123 Lê Lợi",
        Phone = "0900000001",
        Latitude = 16.06,
        Longitude = 108.21,
        ApplicationStatus = RestaurantApplicationStatus.Approved,
        IsOpen = true
    };

    private static Order CreateOrder(
        User customer,
        Restaurant restaurant,
        string code,
        DateTime createdAt,
        OrderStatus status,
        PaymentMethod paymentMethod,
        PaymentStatus paymentStatus) => new()
    {
        Customer = customer,
        CustomerId = customer.Id,
        Restaurant = restaurant,
        RestaurantId = restaurant.Id,
        OrderCode = code,
        ShippingAddress = "456 Nguyễn Huệ",
        ShippingLatitude = 16.05,
        ShippingLongitude = 108.20,
        ReceiverName = customer.FullName,
        ReceiverPhone = customer.Phone,
        Subtotal = 100_000m,
        ShippingFee = 15_000m,
        TotalAmount = 115_000m,
        CreatedAt = createdAt,
        OrderDetail = new OrderDetail
        {
            Status = status,
            PaymentMethod = paymentMethod,
            PaymentStatus = paymentStatus
        }
    };
}
