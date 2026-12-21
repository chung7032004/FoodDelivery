using FoodDelivery.Entities;
using FoodDelivery.Repositories.Implements;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Implements;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Tests;

public class WalletServiceTests
{
    [Fact]
    public async Task CreditAndDebitPersistBalancesAndLedgerEntries()
    {
        await using var database = await WalletDatabase.CreateAsync();
        var service = CreateService(database.Context);

        await service.CreditAsync(database.UserId, 100m, WalletTransactionType.TopUp, null, "Test top-up");
        await service.DebitAsync(database.UserId, 35m, WalletTransactionType.OrderPayment, null, "Test wallet payment");

        var balance = await service.GetBalanceAsync(database.UserId);
        var history = await service.GetHistoryAsync(database.UserId, 1, 20);

        Assert.Equal(65m, balance.Data!.Balance);
        Assert.Equal(2, history.Data!.Data.Count());
        Assert.Equal(2, await database.Context.WalletTransactions.CountAsync());
    }

    [Fact]
    public async Task DebitRejectsInsufficientBalanceWithoutWritingTransaction()
    {
        await using var database = await WalletDatabase.CreateAsync();
        var service = CreateService(database.Context);

        await service.CreditAsync(database.UserId, 20m, WalletTransactionType.TopUp, null, "Test top-up");

        var error = await Assert.ThrowsAsync<FoodDelivery.Common.AppException>(() =>
            service.DebitAsync(database.UserId, 21m, WalletTransactionType.Withdraw, null, "Test withdrawal"));

        Assert.Equal("INSUFFICIENT_WALLET_BALANCE", error.ErrorCode);
        Assert.Equal(20m, (await service.GetBalanceAsync(database.UserId)).Data!.Balance);
        Assert.Single(await database.Context.WalletTransactions.ToListAsync());
    }

    [Fact]
    public async Task DuplicateOrderRefundDoesNotCreditTheWalletTwice()
    {
        await using var database = await WalletDatabase.CreateAsync();
        var service = CreateService(database.Context);
        var restaurant = new Restaurant
        {
            OwnerId = database.UserId,
            Name = "Refund test restaurant",
            Address = "Test address",
            Phone = "0900000000"
        };
        var order = new Order
        {
            CustomerId = database.UserId,
            Restaurant = restaurant,
            OrderCode = $"TEST-{Guid.NewGuid():N}",
            ShippingAddress = "Test address",
            ReceiverName = "Wallet Test",
            ReceiverPhone = "0900000000",
            Subtotal = 80m,
            TotalAmount = 80m,
            OrderDetail = new OrderDetail
            {
                Status = OrderStatus.Cancelled,
                PaymentMethod = PaymentMethod.VnPay,
                PaymentStatus = PaymentStatus.Unpaid
            }
        };
        database.Context.Orders.Add(order);
        await database.Context.SaveChangesAsync();

        await service.CreditAsync(
            database.UserId,
            80m,
            WalletTransactionType.OrderRefund,
            order.Id,
            "Order refund");
        await service.CreditAsync(
            database.UserId,
            80m,
            WalletTransactionType.OrderRefund,
            order.Id,
            "Duplicate order refund");

        Assert.Equal(80m, (await service.GetBalanceAsync(database.UserId)).Data!.Balance);
        Assert.Single(await database.Context.WalletTransactions.ToListAsync());
    }

    [Fact]
    public async Task TransactionTypeMustMatchWalletBalanceDirection()
    {
        await using var database = await WalletDatabase.CreateAsync();
        var service = CreateService(database.Context);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.CreditAsync(
                database.UserId,
                10m,
                WalletTransactionType.OrderPayment,
                Guid.NewGuid(),
                "Invalid payment credit"));

        Assert.Empty(await database.Context.WalletTransactions.ToListAsync());
    }

    [Fact]
    public async Task ConcurrentWalletUpdatesUseRowVersionInsteadOfOverwritingBalance()
    {
        await using var database = await WalletDatabase.CreateAsync();
        var service = CreateService(database.Context);
        await service.CreditAsync(database.UserId, 100m, WalletTransactionType.TopUp, null, "Test top-up");

        await using var firstContext = database.CreateContext();
        await using var staleContext = database.CreateContext();
        var firstWallet = await firstContext.Wallets.SingleAsync();
        var staleWallet = await staleContext.Wallets.SingleAsync();

        firstWallet.Balance += 10m;
        firstWallet.RowVersion++;
        await firstContext.SaveChangesAsync();

        staleWallet.Balance += 50m;
        staleWallet.RowVersion++;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => staleContext.SaveChangesAsync());

        Assert.Equal(110m, await database.Context.Wallets.Select(wallet => wallet.Balance).SingleAsync());
    }

    private static WalletService CreateService(FoodContext context) =>
        new(new WalletRepository(context), new UnitOfWork(context));

    private sealed class WalletDatabase : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;

        private WalletDatabase(SqliteConnection connection, FoodContext context, Guid userId)
        {
            _connection = connection;
            Context = context;
            UserId = userId;
        }

        public FoodContext Context { get; }
        public Guid UserId { get; }

        public static async Task<WalletDatabase> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
                .UseSqlite(connection)
                .Options);
            await context.Database.EnsureCreatedAsync();

            var user = new User
            {
                FullName = "Wallet Test",
                Email = $"{Guid.NewGuid():N}@example.test",
                Phone = "0900000000"
            };
            context.Users.Add(user);
            await context.SaveChangesAsync();

            return new WalletDatabase(connection, context, user.Id);
        }

        public FoodContext CreateContext() =>
            new(new DbContextOptionsBuilder<FoodContext>().UseSqlite(_connection).Options);

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }
}
