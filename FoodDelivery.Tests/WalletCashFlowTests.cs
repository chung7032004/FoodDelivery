using FoodDelivery.DTOs.Finance;
using FoodDelivery.DTOs.Wallet;
using FoodDelivery.Entities;
using FoodDelivery.Repositories;
using FoodDelivery.Repositories.Implements;
using FoodDelivery.Service.Implements;
using FoodDelivery.Service.Implements.Finance;
using FoodDelivery.Service.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace FoodDelivery.Tests;

public class WalletCashFlowTests
{
    [Fact]
    public async Task WalletTopUp_VnPayCallbackIsIdempotentAndCreditsBalanceOnce()
    {
        await using var harness = await CashFlowHarness.CreateAsync();

        var created = await harness.TopUpService.CreateTopUpAsync(
            harness.CustomerId,
            new CreateWalletTopUpRequest { Amount = 200_000m, Method = "VnPay", Note = "Nạp ví đặt đồ ăn" },
            new DefaultHttpContext());

        Assert.True(created.IsSuccess);
        Assert.Equal("Pending", created.Data!.Status);
        Assert.Contains("vnpay-mock", created.Data.PaymentUrl);

        // Sai số tiền phải bị từ chối
        var wrongAmt = await harness.TopUpService.ProcessVnPayCallbackAsync(created.Data.Id, 100_000L * 100, "VNP-ERR");
        Assert.False(wrongAmt.IsSuccess);
        Assert.Equal("INVALID_PAYMENT_AMOUNT", wrongAmt.ErrorCode);

        // Callback lần 1 -> cộng 200.000đ
        var cb1 = await harness.TopUpService.ProcessVnPayCallbackAsync(created.Data.Id, 200_000L * 100, "VNP-123456");
        Assert.True(cb1.IsSuccess);
        Assert.Equal("Completed", cb1.Data!.Status);

        // Callback lần 2 (trùng IPN + return URL) -> idempotent, KHÔNG cộng 2 lần
        var cb2 = await harness.TopUpService.ProcessVnPayCallbackAsync(created.Data.Id, 200_000L * 100, "VNP-123456");
        Assert.True(cb2.IsSuccess);

        var balance = await harness.WalletService.GetBalanceAsync(harness.CustomerId);
        Assert.Equal(200_000m, balance.Data!.Balance);
    }

    [Fact]
    public async Task WalletTopUp_BankTransferAdminApproveCreditsShipperAndUnlocksCod()
    {
        await using var harness = await CashFlowHarness.CreateAsync();

        // Shipper đang nợ COD -220k (vượt hạn mức 200k -> bị khóa COD)
        await harness.WalletService.DebitAllowNegativeAsync(
            harness.ShipperUserId,
            220_000m,
            WalletTransactionType.CodSettlementDeduction,
            null,
            "Nợ COD");

        var created = await harness.TopUpService.CreateTopUpAsync(
            harness.ShipperUserId,
            new CreateWalletTopUpRequest { Amount = 250_000m, Method = "BankTransfer", Note = "Chuyển khoản bù COD" },
            null);
        Assert.True(created.IsSuccess);
        Assert.Null(created.Data!.PaymentUrl);

        // Admin duyệt chuyển khoản -> cộng 250k -> ví Shipper thành +30k
        var approved = await harness.TopUpService.ApproveTopUpByAdminAsync(
            harness.AdminId,
            created.Data.Id,
            new ApproveWalletTopUpRequest { GatewayTransactionNo = "FT261226999" });

        Assert.True(approved.IsSuccess);
        Assert.Equal("Completed", approved.Data!.Status);
        Assert.Equal("Admin Tài Chính", approved.Data.ReviewedByAdminName);

        var balance = await harness.WalletService.GetBalanceAsync(harness.ShipperUserId);
        Assert.Equal(30_000m, balance.Data!.Balance);
    }

    [Fact]
    public async Task Withdrawal_ReservesBalancePreventsDoubleSpendAndRefundsOnReject()
    {
        await using var harness = await CashFlowHarness.CreateAsync();

        // Chủ quán có 500.000đ trong ví từ doanh thu đơn hàng
        await harness.WalletService.CreditAsync(
            harness.OwnerId,
            500_000m,
            WalletTransactionType.RestaurantPayout,
            null,
            "Doanh thu đối soát");

        // Tạo lệnh rút 350.000đ -> trừ tạm giữ ngay, ví còn 150.000đ
        var wd1 = await harness.WithdrawalService.CreateWithdrawalAsync(
            harness.OwnerId,
            new CreateWithdrawalRequestDto
            {
                Amount = 350_000m,
                BankName = "Vietcombank",
                BankAccountNumber = "0123456789",
                BankAccountHolder = "CHU QUAN HIGHLAND"
            });
        Assert.True(wd1.IsSuccess);
        Assert.Equal("Pending", wd1.Data!.Status);
        Assert.Equal(150_000m, (await harness.WalletService.GetBalanceAsync(harness.OwnerId)).Data!.Balance);

        // Thử rút thêm 200.000đ cùng lúc -> bị chặn (chống rút trùng số dư)
        var doubleSpend = await harness.WithdrawalService.CreateWithdrawalAsync(
            harness.OwnerId,
            new CreateWithdrawalRequestDto
            {
                Amount = 200_000m,
                BankName = "Vietcombank",
                BankAccountNumber = "0123456789",
                BankAccountHolder = "CHU QUAN HIGHLAND"
            });
        Assert.False(doubleSpend.IsSuccess);
        Assert.Equal("INSUFFICIENT_WALLET_BALANCE", doubleSpend.ErrorCode);

        // Admin từ chối lệnh rút 350.000đ -> TỰ ĐỘNG hoàn 350.000đ về lại ví (thành 500.000đ)
        var rejected = await harness.WithdrawalService.RejectWithdrawalAsync(
            harness.AdminId,
            wd1.Data.Id,
            new RejectWithdrawalRequestDto { AdminNote = "Sai số tài khoản ngân hàng" });
        Assert.True(rejected.IsSuccess);
        Assert.Equal("Rejected", rejected.Data!.Status);
        Assert.Equal(500_000m, (await harness.WalletService.GetBalanceAsync(harness.OwnerId)).Data!.Balance);

        // Chủ quán tạo lại lệnh rút 300.000đ và Admin duyệt kèm mã UNC
        var wd2 = await harness.WithdrawalService.CreateWithdrawalAsync(
            harness.OwnerId,
            new CreateWithdrawalRequestDto
            {
                Amount = 300_000m,
                BankName = "MB Bank",
                BankAccountNumber = "9999888877",
                BankAccountHolder = "CHU QUAN HIGHLAND"
            });
        var approved = await harness.WithdrawalService.ApproveWithdrawalAsync(
            harness.AdminId,
            wd2.Data!.Id,
            new ApproveWithdrawalRequestDto { BankTransferReference = "UNC-20261226-01", AdminNote = "Đã chuyển khoản" });

        Assert.True(approved.IsSuccess);
        Assert.Equal("Approved", approved.Data!.Status);
        Assert.Equal("UNC-20261226-01", approved.Data.BankTransferReference);
        Assert.Equal(200_000m, (await harness.WalletService.GetBalanceAsync(harness.OwnerId)).Data!.Balance);
    }

    [Fact]
    public void AccountingEquilibrium_CustomerTotalWithPlatformFeeEqualsExactSumOfAllPayouts()
    {
        var calculator = new StandardOrderSettlementCalculator();
        var settings = new PlatformWallet
        {
            RestaurantCommissionRate = 0.20m,
            ShipperCommissionRate = 0.20m,
            PlatformFeePerOrder = 3_000m
        };

        var order = new Order
        {
            Subtotal = 100_000m,
            ShippingFee = 20_000m,
            PlatformFee = 3_000m,
            FoodDiscountAmount = 15_000m,
            ShippingDiscountAmount = 5_000m,
            TotalAmount = (100_000m - 15_000m) + (20_000m - 5_000m) + 3_000m, // 103.000đ
            Voucher = new Voucher { Scope = VoucherScope.Platform, Code = "SAN20K" }
        };

        var calc = calculator.Calculate(order, settings);

        // Phương trình cân bằng kế toán tuyệt đối:
        // Tiền Khách trả (103k) = Quán thực nhận (80k) + Shipper thực nhận (16k) + Sàn thực thu (7k)
        Assert.Equal(103_000m, order.TotalAmount);
        Assert.Equal(order.TotalAmount, calc.RestaurantNetPayout + calc.ShipperNetPayout + calc.PlatformNetRevenue);
    }

    private sealed class CashFlowHarness : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        public FoodContext Context { get; }
        public WalletService WalletService { get; }
        public WalletTopUpService TopUpService { get; }
        public WithdrawalService WithdrawalService { get; }
        public Guid AdminId { get; }
        public Guid CustomerId { get; }
        public Guid OwnerId { get; }
        public Guid ShipperUserId { get; }

        private CashFlowHarness(
            SqliteConnection connection,
            FoodContext context,
            WalletService walletService,
            WalletTopUpService topUpService,
            WithdrawalService withdrawalService,
            Guid adminId,
            Guid customerId,
            Guid ownerId,
            Guid shipperUserId)
        {
            _connection = connection;
            Context = context;
            WalletService = walletService;
            TopUpService = topUpService;
            WithdrawalService = withdrawalService;
            AdminId = adminId;
            CustomerId = customerId;
            OwnerId = ownerId;
            ShipperUserId = shipperUserId;
        }

        public static async Task<CashFlowHarness> CreateAsync()
        {
            var connection = new SqliteConnection("DataSource=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<FoodContext>()
                .UseSqlite(connection)
                .Options;
            var context = new FoodContext(options);
            await context.Database.EnsureCreatedAsync();

            var admin = MakeUser("admin@eatrush.vn", "Admin Tài Chính", "0901000010");
            var customer = MakeUser("khach@eatrush.vn", "Khách Hàng A", "0901000011");
            var owner = MakeUser("quan@eatrush.vn", "Chủ Quán Highland", "0901000012");
            var shipper = MakeUser("shipper@eatrush.vn", "Tài Xế B", "0901000013");
            context.Users.AddRange(admin, customer, owner, shipper);
            await context.SaveChangesAsync();

            var uow = new UnitOfWork(context);
            var walletRepo = new WalletRepository(context);
            var walletService = new WalletService(walletRepo, uow);

            var vnPayMock = new Mock<IVnPayService>();
            vnPayMock
                .Setup(v => v.CreateTopUpPaymentUrl(It.IsAny<WalletTopUp>(), It.IsAny<HttpContext>()))
                .Returns((WalletTopUp t, HttpContext _) => $"https://vnpay-mock.local/pay?ref={t.Id}&amount={t.Amount}");

            var topUpService = new WalletTopUpService(context, walletService, vnPayMock.Object, uow);
            var withdrawalService = new WithdrawalService(context, walletService, uow);

            return new CashFlowHarness(
                connection,
                context,
                walletService,
                topUpService,
                withdrawalService,
                admin.Id,
                customer.Id,
                owner.Id,
                shipper.Id);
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
