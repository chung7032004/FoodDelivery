using FoodDelivery.DTOs.Finance;
using FoodDelivery.Entities;
using FoodDelivery.Repositories;
using FoodDelivery.Repositories.Implements;
using FoodDelivery.Service.Implements;
using FoodDelivery.Service.Implements.Finance;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Tests;

public class PlatformFinanceTests
{
    [Fact]
    public void Calculator_SplitsCommissionPlatformFeeAndVoucherSubsidyAccurately()
    {
        var calculator = new StandardOrderSettlementCalculator();
        var settings = new PlatformWallet
        {
            RestaurantCommissionRate = 0.20m,
            ShipperCommissionRate = 0.20m,
            PlatformFeePerOrder = 3000m
        };

        var platformVoucherOrder = new Order
        {
            Subtotal = 100_000m,
            ShippingFee = 20_000m,
            FoodDiscountAmount = 10_000m,
            ShippingDiscountAmount = 0m,
            Voucher = new Voucher { Scope = VoucherScope.Platform, Code = "SAN10K" }
        };

        var result = calculator.Calculate(platformVoucherOrder, settings);

        Assert.Equal(20_000m, result.RestaurantCommissionAmount);
        Assert.Equal(4_000m, result.ShipperCommissionAmount);
        Assert.Equal(3_000m, result.PlatformFee);
        Assert.Equal(10_000m, result.PlatformVoucherSubsidy);
        Assert.Equal(80_000m, result.RestaurantNetPayout);
        Assert.Equal(16_000m, result.ShipperNetPayout);
        // 20k + 4k + 3k - 10k = 17k
        Assert.Equal(17_000m, result.PlatformNetRevenue);

        // Voucher do Quán tài trợ -> Quán chịu phần FoodDiscountAmount, Sàn không bị trừ trợ giá món
        var restaurantVoucherOrder = new Order
        {
            Subtotal = 100_000m,
            ShippingFee = 20_000m,
            FoodDiscountAmount = 10_000m,
            ShippingDiscountAmount = 0m,
            Voucher = new Voucher { Scope = VoucherScope.Restaurant, Code = "QUAN10K" }
        };

        var restResult = calculator.Calculate(restaurantVoucherOrder, settings);
        Assert.Equal(0m, restResult.PlatformVoucherSubsidy);
        Assert.Equal(70_000m, restResult.RestaurantNetPayout); // 100k - 20k - 10k
        Assert.Equal(27_000m, restResult.PlatformNetRevenue);  // 20k + 4k + 3k
    }

    [Fact]
    public async Task SettleOrderAsync_OnlineOrderCreditsTreasuryAndPartnerWalletsIdempotently()
    {
        await using var harness = await FinanceTestHarness.CreateAsync();

        var order = await harness.SeedCompletedOrderAsync("ORD-ONLINE-01", PaymentMethod.VnPay, 100_000m, 20_000m);

        // Gọi đối soát lần 1
        var first = await harness.SettlementService.SettleOrderAsync(order.Id, harness.Admin1Id);
        Assert.True(first.IsSuccess);
        Assert.NotNull(first.Data);
        Assert.Equal(27_000m, first.Data!.PlatformNetRevenue);
        Assert.Equal(80_000m, first.Data.RestaurantNetPayout);
        Assert.Equal(16_000m, first.Data.ShipperNetPayout);
        Assert.True(first.Data.PartnerWalletsCredited);

        // Gọi đối soát lần 2 (kiểm tra idempotency: tuyệt đối không cộng tiền 2 lần)
        var second = await harness.SettlementService.SettleOrderAsync(order.Id, harness.Admin2Id);
        Assert.True(second.IsSuccess);
        Assert.Equal(first.Data.Id, second.Data!.Id);

        var summary = await harness.FinanceService.GetSummaryAsync();
        Assert.True(summary.IsSuccess);
        Assert.Equal(PlatformWallet.SystemWalletCode, summary.Data!.WalletCode);
        Assert.Equal(27_000m, summary.Data.Balance);
        Assert.Equal(1, summary.Data.SettledOrderCount);

        var ownerBalance = await harness.WalletService.GetBalanceAsync(harness.RestaurantOwnerId);
        var shipperBalance = await harness.WalletService.GetBalanceAsync(harness.ShipperUserId);
        Assert.Equal(80_000m, ownerBalance.Data!.Balance);
        Assert.Equal(16_000m, shipperBalance.Data!.Balance);
    }

    [Fact]
    public async Task MultiAdmin_SharesSingleTreasuryWalletAndTracksAuditPerAdmin()
    {
        await using var harness = await FinanceTestHarness.CreateAsync();

        // Admin 1 thay đổi biểu phí sàn (18% quán, 15% ship, 5.000đ phí nền tảng)
        var settingsRes = await harness.FinanceService.UpdateSettingsAsync(harness.Admin1Id, new UpdatePlatformFinanceSettingsRequest
        {
            RestaurantCommissionRate = 0.18m,
            ShipperCommissionRate = 0.15m,
            PlatformFeePerOrder = 5_000m
        });
        Assert.True(settingsRes.IsSuccess);
        Assert.Equal(harness.Admin1Id, settingsRes.Data!.UpdatedByAdminId);
        Assert.Equal("Admin Một", settingsRes.Data.UpdatedByAdminName);

        // Đơn hoàn thành áp dụng biểu phí mới: 100k*18% + 20k*15% + 5k = 26.000đ
        var order = await harness.SeedCompletedOrderAsync("ORD-MULTI-01", PaymentMethod.Cash, 100_000m, 20_000m);
        var settled = await harness.SettlementService.SettleOrderAsync(order.Id, harness.ShipperUserId);
        Assert.True(settled.IsSuccess);
        Assert.Equal(26_000m, settled.Data!.PlatformNetRevenue);
        Assert.False(settled.Data.PartnerWalletsCredited); // COD không cộng trùng ví online

        // Admin 2 rút 10.000đ từ CÙNG 1 quỹ chung
        var withdrawRes = await harness.FinanceService.WithdrawAsync(harness.Admin2Id, new PlatformWalletWithdrawRequest
        {
            Amount = 10_000m,
            Description = "Rút doanh thu đợt 1 về tài khoản công ty"
        });
        Assert.True(withdrawRes.IsSuccess);
        Assert.Equal(-10_000m, withdrawRes.Data!.Amount);
        Assert.Equal(16_000m, withdrawRes.Data.BalanceAfter);
        Assert.Equal(harness.Admin2Id, withdrawRes.Data.PerformedByAdminId);
        Assert.Equal("Admin Hai", withdrawRes.Data.PerformedByAdminName);

        // Rút vượt quá số dư 16.000đ phải bị chặn (409 Conflict)
        var overWithdraw = await harness.FinanceService.WithdrawAsync(harness.Admin1Id, new PlatformWalletWithdrawRequest
        {
            Amount = 50_000m,
            Description = "Thử rút vượt số dư quỹ"
        });
        Assert.False(overWithdraw.IsSuccess);
        Assert.Equal("INSUFFICIENT_PLATFORM_BALANCE", overWithdraw.ErrorCode);

        // Cả hệ thống vẫn chỉ tồn tại ĐÚNG 1 dòng PlatformWallet duy nhất
        Assert.Equal(1, await harness.Context.PlatformWallets.CountAsync());
    }

    [Fact]
    public async Task BackfillCompletedOrdersAsync_SettlesOnlyUnsettledCompletedOrders()
    {
        await using var harness = await FinanceTestHarness.CreateAsync();

        await harness.SeedCompletedOrderAsync("ORD-OLD-01", PaymentMethod.VnPay, 50_000m, 15_000m);
        await harness.SeedCompletedOrderAsync("ORD-OLD-02", PaymentMethod.Wallet, 100_000m, 20_000m);

        var before = await harness.FinanceService.GetSummaryAsync();
        Assert.Equal(2, before.Data!.UnsettledCompletedOrderCount);

        var backfill = await harness.FinanceService.BackfillCompletedOrdersAsync(harness.Admin1Id);
        Assert.True(backfill.IsSuccess);
        Assert.Equal(2, backfill.Data!.SettledCount);
        // Đơn 1: 10k + 3k + 3k = 16k; Đơn 2: 20k + 4k + 3k = 27k -> Tổng 43k
        Assert.Equal(43_000m, backfill.Data.AddedPlatformNetRevenue);

        var after = await harness.FinanceService.GetSummaryAsync();
        Assert.Equal(0, after.Data!.UnsettledCompletedOrderCount);
        Assert.Equal(43_000m, after.Data.Balance);
    }

    private sealed class FinanceTestHarness : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        public FoodContext Context { get; }
        public WalletService WalletService { get; }
        public OrderSettlementService SettlementService { get; }
        public PlatformFinanceService FinanceService { get; }

        public Guid Admin1Id { get; }
        public Guid Admin2Id { get; }
        public Guid CustomerId { get; }
        public Guid RestaurantOwnerId { get; }
        public Guid ShipperUserId { get; }
        public Guid RestaurantId { get; }
        public Guid ShipperId { get; }

        private FinanceTestHarness(
            SqliteConnection connection,
            FoodContext context,
            WalletService walletService,
            OrderSettlementService settlementService,
            PlatformFinanceService financeService,
            Guid admin1Id,
            Guid admin2Id,
            Guid customerId,
            Guid restaurantOwnerId,
            Guid shipperUserId,
            Guid restaurantId,
            Guid shipperId)
        {
            _connection = connection;
            Context = context;
            WalletService = walletService;
            SettlementService = settlementService;
            FinanceService = financeService;
            Admin1Id = admin1Id;
            Admin2Id = admin2Id;
            CustomerId = customerId;
            RestaurantOwnerId = restaurantOwnerId;
            ShipperUserId = shipperUserId;
            RestaurantId = restaurantId;
            ShipperId = shipperId;
        }

        public static async Task<FinanceTestHarness> CreateAsync()
        {
            var connection = new SqliteConnection("DataSource=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<FoodContext>()
                .UseSqlite(connection)
                .Options;
            var context = new FoodContext(options);
            await context.Database.EnsureCreatedAsync();

            var admin1 = MakeUser("admin1@eatrush.vn", "Admin Một", "0901000001");
            var admin2 = MakeUser("admin2@eatrush.vn", "Admin Hai", "0901000002");
            var customer = MakeUser("customer@eatrush.vn", "Khách Hàng", "0901000003");
            var owner = MakeUser("owner@eatrush.vn", "Chủ Quán Highland", "0901000004");
            var shipperUser = MakeUser("shipper@eatrush.vn", "Tài Xế A", "0901000005");
            context.Users.AddRange(admin1, admin2, customer, owner, shipperUser);

            var restaurant = new Restaurant
            {
                Id = Guid.NewGuid(),
                OwnerId = owner.Id,
                Name = "Highland Đà Nẵng",
                Address = "123 Lê Duẩn",
                Phone = "0901111111",
                ApplicationStatus = RestaurantApplicationStatus.Approved,
                IsOpen = true
            };
            var shipper = new Shipper
            {
                Id = Guid.NewGuid(),
                UserId = shipperUser.Id,
                Status = ShipperStatus.Approved,
                IsActive = true,
                VehicleType = "Xe máy",
                VehiclePlate = "43A-12345"
            };
            context.Restaurants.Add(restaurant);
            context.Shippers.Add(shipper);
            await context.SaveChangesAsync();

            var uow = new UnitOfWork(context);
            var walletRepo = new WalletRepository(context);
            var walletService = new WalletService(walletRepo, uow);
            var platformRepo = new PlatformWalletRepository(context);
            var calculator = new StandardOrderSettlementCalculator();
            var settlementService = new OrderSettlementService(context, platformRepo, calculator, walletService, uow);
            var financeService = new PlatformFinanceService(context, platformRepo, settlementService, uow);

            return new FinanceTestHarness(
                connection,
                context,
                walletService,
                settlementService,
                financeService,
                admin1.Id,
                admin2.Id,
                customer.Id,
                owner.Id,
                shipperUser.Id,
                restaurant.Id,
                shipper.Id);
        }

        public async Task<Order> SeedCompletedOrderAsync(
            string orderCode,
            PaymentMethod paymentMethod,
            decimal subtotal,
            decimal shippingFee)
        {
            var order = new Order
            {
                Id = Guid.NewGuid(),
                OrderCode = orderCode,
                CustomerId = CustomerId,
                RestaurantId = RestaurantId,
                ReceiverName = "Khách Hàng",
                ReceiverPhone = "0901000003",
                ShippingAddress = "456 Nguyễn Văn Linh",
                Subtotal = subtotal,
                ShippingFee = shippingFee,
                TotalAmount = subtotal + shippingFee,
                CreatedAt = DateTime.UtcNow,
                OrderDetail = new OrderDetail
                {
                    PaymentMethod = paymentMethod,
                    PaymentStatus = PaymentStatus.Paid,
                    Status = OrderStatus.Completed,
                    ShipperId = ShipperId,
                    ActualDeliveryTime = DateTime.UtcNow
                }
            };
            Context.Orders.Add(order);
            await Context.SaveChangesAsync();
            return order;
        }

        private static User MakeUser(string email, string fullName, string phone) => new()
        {
            Id = Guid.NewGuid(),
            Email = email,
            FullName = fullName,
            Phone = phone,
            PasswordHash = new byte[] { 1, 2, 3 },
            PasswordSalt = new byte[] { 4, 5, 6 },
            CreatedAt = DateTime.UtcNow
        };

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }
}
