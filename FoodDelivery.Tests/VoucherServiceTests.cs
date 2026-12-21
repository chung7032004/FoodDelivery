using FoodDelivery.DTOs.Voucher;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Implementations;
using FoodDelivery.Repositories.Implements;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Implements;
using FoodDelivery.Service.Implements.Voucher;
using FoodDelivery.Service.Interfaces.IVoucher;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace FoodDelivery.Tests;

public class VoucherServiceTests
{
    private static IVoucherDiscountResolver CreateResolver() =>
        new VoucherDiscountResolver(new IVoucherDiscountStrategy[]
        {
            new PercentageDiscountStrategy(),
            new FixedAmountDiscountStrategy(),
            new FreeShipDiscountStrategy()
        });

    [Fact]
    public void DiscountStrategiesRespectCapsAndBounds()
    {
        var resolver = CreateResolver();

        var percentVoucher = new Voucher
        {
            DiscountType = VoucherDiscountType.Percentage,
            DiscountValue = 20,
            MaxDiscountAmount = 30_000m
        };
        var percentBreakdown = resolver.Resolve(VoucherDiscountType.Percentage)
            .Calculate(percentVoucher, subtotal: 250_000m, shippingFee: 20_000m);
        Assert.Equal(30_000m, percentBreakdown.FoodDiscount);
        Assert.Equal(0m, percentBreakdown.ShippingDiscount);

        var fixedVoucher = new Voucher
        {
            DiscountType = VoucherDiscountType.FixedAmount,
            DiscountValue = 50_000m
        };
        var fixedBreakdown = resolver.Resolve(VoucherDiscountType.FixedAmount)
            .Calculate(fixedVoucher, subtotal: 35_000m, shippingFee: 15_000m);
        Assert.Equal(35_000m, fixedBreakdown.FoodDiscount);

        var freeShipVoucher = new Voucher
        {
            DiscountType = VoucherDiscountType.FreeShip,
            DiscountValue = 25_000m,
            MaxDiscountAmount = 15_000m
        };
        var freeShipBreakdown = resolver.Resolve(VoucherDiscountType.FreeShip)
            .Calculate(freeShipVoucher, subtotal: 100_000m, shippingFee: 20_000m);
        Assert.Equal(0m, freeShipBreakdown.FoodDiscount);
        Assert.Equal(15_000m, freeShipBreakdown.ShippingDiscount);
    }

    [Fact]
    public async Task RestaurantOwnerCannotCreateFreeShipVoucher()
    {
        var ownerId = Guid.NewGuid();
        var restaurant = new Restaurant
        {
            OwnerId = ownerId,
            Name = "Quán Test",
            ApplicationStatus = RestaurantApplicationStatus.Approved
        };
        var restaurantRepo = new Mock<IRestaurantRepository>();
        restaurantRepo.Setup(r => r.GetRestaurantByUserIdAsync(ownerId)).ReturnsAsync(restaurant);

        var service = new VoucherService(
            Mock.Of<IVoucherRepository>(),
            restaurantRepo.Object,
            CreateResolver(),
            Mock.Of<IUnitOfWork>());

        var result = await service.CreateRestaurantVoucherAsync(ownerId, new CreateVoucherDto
        {
            Code = "FREESHIPTEST",
            Title = "Miễn phí ship",
            DiscountType = VoucherDiscountType.FreeShip,
            DiscountValue = 20_000m,
            StartAt = DateTime.UtcNow,
            EndAt = DateTime.UtcNow.AddDays(5),
            UsageLimitPerUser = 1
        });

        Assert.False(result.IsSuccess);
        Assert.Equal("FREESHIP_PLATFORM_ONLY", result.ErrorCode);
    }

    [Fact]
    public async Task PreviewRejectsWrongRestaurantAndMinOrderNotMet()
    {
        var userId = Guid.NewGuid();
        var restaurantA = Guid.NewGuid();
        var restaurantB = Guid.NewGuid();
        var voucher = new Voucher
        {
            Code = "QUANA20K",
            Title = "Giảm 20k quán A",
            Scope = VoucherScope.Restaurant,
            RestaurantId = restaurantA,
            DiscountType = VoucherDiscountType.FixedAmount,
            DiscountValue = 20_000m,
            MinOrderAmount = 100_000m,
            StartAt = DateTime.UtcNow.AddHours(-1),
            EndAt = DateTime.UtcNow.AddDays(3),
            UsageLimitPerUser = 1,
            IsActive = true
        };

        var voucherRepo = new Mock<IVoucherRepository>();
        voucherRepo.Setup(r => r.GetByCodeAsync("QUANA20K", It.IsAny<CancellationToken>())).ReturnsAsync(voucher);
        voucherRepo.Setup(r => r.CountUserAppliedUsagesAsync(voucher.Id, userId, It.IsAny<CancellationToken>())).ReturnsAsync(0);

        var service = new VoucherService(
            voucherRepo.Object,
            Mock.Of<IRestaurantRepository>(),
            CreateResolver(),
            Mock.Of<IUnitOfWork>());

        var wrongRestaurant = await service.PreviewAsync(userId, new VoucherPreviewRequestDto
        {
            Code = "quana20k",
            RestaurantId = restaurantB,
            Subtotal = 150_000m,
            ShippingFee = 15_000m
        });
        Assert.False(wrongRestaurant.IsSuccess);
        Assert.Equal("VOUCHER_WRONG_RESTAURANT", wrongRestaurant.ErrorCode);

        var belowMin = await service.PreviewAsync(userId, new VoucherPreviewRequestDto
        {
            Code = "quana20k",
            RestaurantId = restaurantA,
            Subtotal = 80_000m,
            ShippingFee = 15_000m
        });
        Assert.False(belowMin.IsSuccess);
        Assert.Equal("VOUCHER_MIN_ORDER_NOT_MET", belowMin.ErrorCode);

        var valid = await service.PreviewAsync(userId, new VoucherPreviewRequestDto
        {
            Code = "quana20k",
            RestaurantId = restaurantA,
            Subtotal = 120_000m,
            ShippingFee = 15_000m
        });
        Assert.True(valid.IsSuccess);
        Assert.Equal(20_000m, valid.Data!.FoodDiscountAmount);
        Assert.Equal(115_000m, valid.Data.FinalTotalAmount);
    }

    [Fact]
    public async Task ReserveReleaseAndRecalculateWorkEndToEndWithSqlite()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
            .UseSqlite(connection)
            .Options);
        await context.Database.EnsureCreatedAsync();

        var admin = new User { FullName = "Admin", Email = "admin@test.local", Phone = "0900000001" };
        var customer = new User { FullName = "Customer", Email = "cus@test.local", Phone = "0900000002" };
        var restaurant = new Restaurant
        {
            Owner = admin,
            OwnerId = admin.Id,
            Name = "Quán Ngon",
            Address = "123 Lê Lợi",
            Phone = "0900000003",
            ApplicationStatus = RestaurantApplicationStatus.Approved
        };
        var voucher = new Voucher
        {
            Code = "SAVE10",
            Title = "Giảm 10%",
            Scope = VoucherScope.Platform,
            DiscountType = VoucherDiscountType.Percentage,
            DiscountValue = 10,
            MaxDiscountAmount = 25_000m,
            MinOrderAmount = 100_000m,
            StartAt = DateTime.UtcNow.AddHours(-1),
            EndAt = DateTime.UtcNow.AddDays(5),
            UsageLimit = 1,
            UsageLimitPerUser = 1,
            IsActive = true,
            CreatedByUser = admin,
            CreatedByUserId = admin.Id
        };
        var order = new Order
        {
            Customer = customer,
            CustomerId = customer.Id,
            Restaurant = restaurant,
            RestaurantId = restaurant.Id,
            OrderCode = "FD-VOUCHER-01",
            ShippingAddress = "456 Nguyễn Huệ",
            ReceiverName = "Customer",
            ReceiverPhone = "0900000002",
            Subtotal = 200_000m,
            ShippingFee = 20_000m,
            TotalAmount = 220_000m,
            OrderDetail = new OrderDetail { Status = OrderStatus.Pending }
        };

        context.Users.AddRange(admin, customer);
        context.Restaurants.Add(restaurant);
        context.Vouchers.Add(voucher);
        context.Orders.Add(order);
        await context.SaveChangesAsync();

        var voucherRepo = new VoucherRepository(context);
        var unitOfWork = new UnitOfWork(context);
        var service = new VoucherService(voucherRepo, new RestaurantRepository(context), CreateResolver(), unitOfWork);

        // 1. Reserve voucher on order
        var applied = await service.ReserveAndApplyForOrderAsync(
            customer.Id, order.Id, "SAVE10", restaurant.Id, 200_000m, 20_000m);
        Assert.True(applied.IsSuccess);
        Assert.Equal(20_000m, applied.Data!.FoodDiscountAmount);

        order.VoucherId = applied.Data.VoucherId;
        order.VoucherCode = applied.Data.VoucherCode;
        order.FoodDiscountAmount = applied.Data.FoodDiscountAmount;
        order.ShippingDiscountAmount = applied.Data.ShippingDiscountAmount;
        await context.SaveChangesAsync();

        var dbVoucher = await context.Vouchers.AsNoTracking().SingleAsync(v => v.Id == voucher.Id);
        Assert.Equal(1, dbVoucher.UsedCount);

        // 2. Second reservation should fail because UsageLimit = 1 is depleted
        var secondAttempt = await service.ReserveAndApplyForOrderAsync(
            admin.Id, Guid.NewGuid(), "SAVE10", restaurant.Id, 200_000m, 20_000m);
        Assert.False(secondAttempt.IsSuccess);
        Assert.Equal("VOUCHER_USAGE_LIMIT_REACHED", secondAttempt.ErrorCode);

        // 3. OutOfStock reduces subtotal to 150,000 (still >= 100,000) -> recalculates discount to 15,000
        order.Subtotal = 150_000m;
        await service.RecalculateForOrderAsync(order);
        await context.SaveChangesAsync();
        Assert.Equal(15_000m, order.FoodDiscountAmount);

        // 4. OutOfStock reduces subtotal to 80,000 (< 100,000) -> auto-releases voucher & decrements UsedCount
        order.Subtotal = 80_000m;
        await service.RecalculateForOrderAsync(order);
        await context.SaveChangesAsync();
        Assert.Null(order.VoucherId);
        Assert.Equal(0m, order.FoodDiscountAmount);

        var releasedVoucher = await context.Vouchers.AsNoTracking().SingleAsync(v => v.Id == voucher.Id);
        Assert.Equal(0, releasedVoucher.UsedCount);
        var releasedUsage = await context.VoucherUsages.AsNoTracking().SingleAsync(u => u.OrderId == order.Id);
        Assert.Equal(VoucherUsageStatus.Released, releasedUsage.Status);
    }
}
