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
        Assert.Equal(17_000m, result.PlatformNetRevenue);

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
        Assert.Equal(70_000m, restResult.RestaurantNetPayout);
        Assert.Equal(27_000m, restResult.PlatformNetRevenue);
    }

    [Fact]
    public async Task SettleOrderAsync_OnlineOrderCreditsTreasuryAndPartnerWalletsIdempotently()
    {
        await using var harness = await FinanceTestHarness.CreateAsync();

        var order = await harness.SeedCompletedOrderAsync("ORD-ONLINE-01", PaymentMethod.VnPay, 100_000m, 20_000m);

        var first = await harness.SettlementService.SettleOrderAsync(order.Id, harness.Admin1Id);
        Assert.True(first.IsSuccess);
        Assert.NotNull(first.Data);
        Assert.Equal(27_000m, first.Data!.PlatformNetRevenue);
        Assert.Equal(80_000m, first.Data.RestaurantNetPayout);
        Assert.Equal(16_000m, first.Data.ShipperNetPayout);
        Assert.Equal(0m, first.Data.ShipperCodDeductionAmount);
        Assert.True(first.Data.PartnerWalletsCredited);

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
    public async Task StandardCodModel_CreditsRestaurantDebitsShipperWalletAndLocksCodAtCreditLimit()
    {
        await using var harness = await FinanceTestHarness.CreateAsync();

        // Cấu hình hạn mức nợ COD = 100.000đ
        await harness.FinanceService.UpdateSettingsAsync(harness.Admin1Id, new UpdatePlatformFinanceSettingsRequest
        {
            RestaurantCommissionRate = 0.20m,
            ShipperCommissionRate = 0.20m,
            PlatformFeePerOrder = 3_000m,
            ShipperCodCreditLimit = 100_000m
        });

        // Đơn COD 100k món + 20k ship = 120k khách trả tiền mặt cho Shipper
        // Quán nhận +80k vào Ví Quán; Shipper hưởng 16k -> bị trừ 120k - 16k = 104k khỏi Ví Shipper (ví thành -104k)
        var codOrder = await harness.SeedCompletedOrderAsync("ORD-COD-01", PaymentMethod.Cash, 100_000m, 20_000m);
        var settled = await harness.SettlementService.SettleOrderAsync(codOrder.Id, harness.ShipperUserId);

        Assert.True(settled.IsSuccess);
        Assert.Equal(104_000m, settled.Data!.ShipperCodDeductionAmount);
        Assert.True(settled.Data.PartnerWalletsCredited);

        var ownerBalance = await harness.WalletService.GetBalanceAsync(harness.RestaurantOwnerId);
        var shipperBalance = await harness.WalletService.GetBalanceAsync(harness.ShipperUserId);
        Assert.Equal(80_000m, ownerBalance.Data!.Balance);
        Assert.Equal(-104_000m, shipperBalance.Data!.Balance);

        // Ví Shipper đang -104k (vượt hạn mức nợ 100k) -> KHÓA nhận đơn COD mới
        var nextCodOrder = new Order { Subtotal = 50_000m, ShippingFee = 15_000m, TotalAmount = 65_000m };
        var codCheck = await harness.CodPolicyService.ValidateCanAcceptOrderAsync(
            harness.ShipperUserId,
            nextCodOrder,
            new OrderDetail { PaymentMethod = PaymentMethod.Cash });
        Assert.False(codCheck.IsSuccess);
        Assert.Equal("SHIPPER_COD_LIMIT_EXCEEDED", codCheck.ErrorCode);

        // Nhưng vẫn ĐƯỢC PHÉP nhận đơn Online (VNPay) để cày tiền công bù nợ
        var onlineCheck = await harness.CodPolicyService.ValidateCanAcceptOrderAsync(
            harness.ShipperUserId,
            nextCodOrder,
            new OrderDetail { PaymentMethod = PaymentMethod.VnPay });
        Assert.True(onlineCheck.IsSuccess);

        // Admin xác nhận thu 150.000đ tiền mặt từ Shipper -> ví Shipper thành +46.000đ -> MỞ KHÓA COD ngay
        var repayRes = await harness.FinanceService.SettleShipperCodDebtAsync(
            harness.Admin2Id,
            harness.ShipperId,
            new SettleShipperCodDebtRequest
            {
                Amount = 150_000m,
                Description = "Biên nhận PT-001 thu tiền mặt COD tại văn phòng"
            });
        Assert.True(repayRes.IsSuccess);
        Assert.Equal(46_000m, repayRes.Data!.WalletBalance);
        Assert.Equal(0m, repayRes.Data.CurrentCodDebt);
        Assert.False(repayRes.Data.IsCodLocked);

        var codCheckAfterRepay = await harness.CodPolicyService.ValidateCanAcceptOrderAsync(
            harness.ShipperUserId,
            nextCodOrder,
            new OrderDetail { PaymentMethod = PaymentMethod.Cash });
        Assert.True(codCheckAfterRepay.IsSuccess);
    }

    [Fact]
    public async Task AutoDispatch_SkipsShipperWhoseWalletExceedsCodCreditLimit()
    {
        await using var harness = await FinanceTestHarness.CreateAsync();

        // Shipper 1 (gần quán hơn nhưng đang nợ COD -250k, vượt hạn mức 200k)
        await harness.WalletService.DebitAllowNegativeAsync(
            harness.ShipperUserId,
            250_000m,
            WalletTransactionType.CodSettlementDeduction,
            null,
            "Công nợ COD cũ");

        // Tạo Shipper 2 (xa hơn nhưng ví = 0đ, đủ hạn mức 200k cho đơn COD 65k)
        var shipper2User = new User
        {
            Id = Guid.NewGuid(),
            Email = "shipper2@eatrush.vn",
            FullName = "Tài Xế Hai",
            Phone = "0901000099",
            PasswordHash = new byte[] { 1, 2, 3 },
            PasswordSalt = new byte[] { 4, 5, 6 },
            CreatedAt = DateTime.UtcNow,
            IsActive = true
        };
        var shipper2 = new Shipper
        {
            Id = Guid.NewGuid(),
            UserId = shipper2User.Id,
            Status = ShipperStatus.Approved,
            IsActive = true,
            IsAvailable = true,
            VehicleType = "Xe máy",
            VehiclePlate = "43B-99999"
        };
        harness.Context.Users.Add(shipper2User);
        harness.Context.Shippers.Add(shipper2);

        var codOrder = new Order
        {
            Id = Guid.NewGuid(),
            OrderCode = "ORD-DISPATCH-COD",
            CustomerId = harness.CustomerId,
            RestaurantId = harness.RestaurantId,
            ReceiverName = "Khách",
            ReceiverPhone = "0901000003",
            ShippingAddress = "Đà Nẵng",
            Subtotal = 50_000m,
            ShippingFee = 15_000m,
            TotalAmount = 65_000m,
            CreatedAt = DateTime.UtcNow,
            OrderDetail = new OrderDetail
            {
                PaymentMethod = PaymentMethod.Cash,
                Status = OrderStatus.Confirmed,
                DispatchStatus = DispatchStatus.Searching
            }
        };
        harness.Context.Orders.Add(codOrder);
        await harness.Context.SaveChangesAsync();

        var shipperRepo = new ShipperRepository(harness.Context);
        var selectedShipperId = await shipperRepo.FindNearestEligibleShipperIdAsync(
            codOrder.Id,
            harness.RestaurantId,
            DateTime.UtcNow);

        // Phải bỏ qua Shipper 1 (đang nợ COD) và chọn Shipper 2
        Assert.Equal(shipper2.Id, selectedShipperId);
    }

    [Fact]
    public async Task MultiAdmin_SharesSingleTreasuryWalletAndTracksAuditPerAdmin()
    {
        await using var harness = await FinanceTestHarness.CreateAsync();

        var settingsRes = await harness.FinanceService.UpdateSettingsAsync(harness.Admin1Id, new UpdatePlatformFinanceSettingsRequest
        {
            RestaurantCommissionRate = 0.18m,
            ShipperCommissionRate = 0.15m,
            PlatformFeePerOrder = 5_000m
        });
        Assert.True(settingsRes.IsSuccess);
        Assert.Equal(harness.Admin1Id, settingsRes.Data!.UpdatedByAdminId);
        Assert.Equal("Admin Một", settingsRes.Data.UpdatedByAdminName);

        var order = await harness.SeedCompletedOrderAsync("ORD-MULTI-01", PaymentMethod.Cash, 100_000m, 20_000m);
        var settled = await harness.SettlementService.SettleOrderAsync(order.Id, harness.ShipperUserId);
        Assert.True(settled.IsSuccess);
        Assert.Equal(26_000m, settled.Data!.PlatformNetRevenue);
        Assert.True(settled.Data.PartnerWalletsCredited);
        Assert.Equal(103_000m, settled.Data.ShipperCodDeductionAmount); // 120k - 17k (85% của 20k)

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

        var overWithdraw = await harness.FinanceService.WithdrawAsync(harness.Admin1Id, new PlatformWalletWithdrawRequest
        {
            Amount = 50_000m,
            Description = "Thử rút vượt số dư quỹ"
        });
        Assert.False(overWithdraw.IsSuccess);
        Assert.Equal("INSUFFICIENT_PLATFORM_BALANCE", overWithdraw.ErrorCode);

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
        public ShipperCodPolicyService CodPolicyService { get; }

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
            ShipperCodPolicyService codPolicyService,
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
            CodPolicyService = codPolicyService;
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
                IsAvailable = true,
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
            var financeService = new PlatformFinanceService(context, platformRepo, settlementService, uow, walletService);
            var codPolicyService = new ShipperCodPolicyService(walletRepo, platformRepo, calculator);

            return new FinanceTestHarness(
                connection,
                context,
                walletService,
                settlementService,
                financeService,
                codPolicyService,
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
            CreatedAt = DateTime.UtcNow,
            IsActive = true
        };

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }
}
