using FoodDelivery.Common;
using FoodDelivery.DTOs.Order;
using FoodDelivery.DTOs.Wallet;
using FoodDelivery.Entities;
using FoodDelivery.Service.Implements;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Tests;

public class IdempotencyTests
{
    [Fact]
    public async Task ExecuteAsync_ReplaysSameOrderResponse_WhenSameIdempotencyKeySentTwice()
    {
        await using var db = await IdempotencyDatabase.CreateAsync();
        var service = new IdempotencyService(db.Context);
        var userId = Guid.NewGuid();
        var key = $"order-{Guid.NewGuid():N}";
        var request = new { productId = Guid.NewGuid(), quantity = 2 };

        var executionCount = 0;
        var createdOrderId = Guid.NewGuid();

        Task<Result<CreateOrderResponseDto>> CreateOrder()
        {
            executionCount++;
            return Task.FromResult(Result<CreateOrderResponseDto>.Success(new CreateOrderResponseDto
            {
                OrderId = createdOrderId,
                OrderCode = "FD-IDEM-001",
                TotalAmount = 95_000m
            }));
        }

        var first = await service.ExecuteAsync(userId, key, "POST /api/orders/buy-now", request, CreateOrder);
        var second = await service.ExecuteAsync(userId, key, "POST /api/orders/buy-now", request, CreateOrder);

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);
        Assert.Equal(1, executionCount);
        Assert.Equal(createdOrderId, first.Data!.OrderId);
        Assert.Equal(createdOrderId, second.Data!.OrderId);
        Assert.Equal("FD-IDEM-001", second.Data!.OrderCode);
        Assert.Single(await db.Context.IdempotencyRecords.ToListAsync());
    }

    [Fact]
    public async Task ExecuteAsync_ReturnsConflict_WhenSameKeyReusedWithDifferentPayload()
    {
        await using var db = await IdempotencyDatabase.CreateAsync();
        var service = new IdempotencyService(db.Context);
        var userId = Guid.NewGuid();
        var key = $"order-{Guid.NewGuid():N}";

        var first = await service.ExecuteAsync(
            userId,
            key,
            "POST /api/orders/direct",
            new { quantity = 1 },
            () => Task.FromResult(Result<CreateOrderResponseDto>.Success(new CreateOrderResponseDto
            {
                OrderId = Guid.NewGuid(),
                OrderCode = "FD-IDEM-002"
            })));

        var second = await service.ExecuteAsync(
            userId,
            key,
            "POST /api/orders/direct",
            new { quantity = 5 },
            () => Task.FromResult(Result<CreateOrderResponseDto>.Success(new CreateOrderResponseDto
            {
                OrderId = Guid.NewGuid(),
                OrderCode = "FD-SHOULD-NOT-RUN"
            })));

        Assert.True(first.IsSuccess);
        Assert.False(second.IsSuccess);
        Assert.Equal("IDEMPOTENCY_KEY_CONFLICT", second.ErrorCode);
        Assert.Equal(409, second.StatusCode);
    }

    [Fact]
    public async Task ExecuteAsync_BlocksConcurrentDuplicateInProgressRequest_ViaUniqueConstraint()
    {
        await using var db = await IdempotencyDatabase.CreateAsync();
        var userId = Guid.NewGuid();
        var key = $"race-{Guid.NewGuid():N}";
        var request = new { amount = 150_000m, bankName = "Vietcombank" };

        // Simulate Request #1 already holding the InProgress lock row in PostgreSQL/SQLite.
        var service1 = new IdempotencyService(db.Context);
        var actionStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowActionFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var firstTask = service1.ExecuteAsync(
            userId,
            key,
            "POST /api/wallet/withdrawals",
            request,
            async () =>
            {
                actionStarted.SetResult(true);
                await allowActionFinish.Task;
                return Result<WithdrawalRequestDto>.Success(BuildWithdrawalDto(Guid.NewGuid(), 150_000m));
            });

        await actionStarted.Task;

        // Request #2 arrives on a separate DbContext while Request #1 is still InProgress.
        await using var secondContext = db.CreateAdditionalContext();
        var service2 = new IdempotencyService(secondContext);
        var secondExecuted = false;
        var secondResult = await service2.ExecuteAsync(
            userId,
            key,
            "POST /api/wallet/withdrawals",
            request,
            () =>
            {
                secondExecuted = true;
                return Task.FromResult(Result<WithdrawalRequestDto>.Success(BuildWithdrawalDto(Guid.NewGuid(), 150_000m)));
            });

        allowActionFinish.SetResult(true);
        var firstResult = await firstTask;

        Assert.True(firstResult.IsSuccess);
        Assert.False(secondResult.IsSuccess);
        Assert.False(secondExecuted);
        Assert.Equal("IDEMPOTENCY_IN_PROGRESS", secondResult.ErrorCode);
        Assert.Equal(409, secondResult.StatusCode);

        // Once Request #1 completes, a subsequent retry with the same key replays the exact Withdrawal Id.
        var thirdResult = await service2.ExecuteAsync(
            userId,
            key,
            "POST /api/wallet/withdrawals",
            request,
            () => Task.FromResult(Result<WithdrawalRequestDto>.Success(BuildWithdrawalDto(Guid.NewGuid(), 999_999m))));

        Assert.True(thirdResult.IsSuccess);
        Assert.Equal(firstResult.Data!.Id, thirdResult.Data!.Id);
    }

    [Fact]
    public async Task ExecuteAsync_ReleasesKey_WhenBusinessValidationFails()
    {
        await using var db = await IdempotencyDatabase.CreateAsync();
        var service = new IdempotencyService(db.Context);
        var userId = Guid.NewGuid();
        var key = $"retry-after-fail-{Guid.NewGuid():N}";
        var request = new { amount = 100_000m };

        var failed = await service.ExecuteAsync(
            userId,
            key,
            "POST /api/wallet/withdrawals",
            request,
            () => Task.FromResult(HttpErrors.BadRequest<WithdrawalRequestDto>("INSUFFICIENT_BALANCE", "Số dư không đủ.")));

        Assert.False(failed.IsSuccess);
        Assert.Empty(await db.Context.IdempotencyRecords.ToListAsync());

        var succeeded = await service.ExecuteAsync(
            userId,
            key,
            "POST /api/wallet/withdrawals",
            request,
            () => Task.FromResult(Result<WithdrawalRequestDto>.Success(BuildWithdrawalDto(Guid.NewGuid(), 100_000m))));

        Assert.True(succeeded.IsSuccess);
        Assert.Single(await db.Context.IdempotencyRecords.ToListAsync());
    }

    private static WithdrawalRequestDto BuildWithdrawalDto(Guid id, decimal amount) =>
        new(
            id,
            "WD-TEST-001",
            Guid.NewGuid(),
            "Test User",
            "test@example.com",
            amount,
            "Vietcombank",
            "0123456789",
            "TEST USER",
            "Pending",
            null,
            null,
            null,
            null,
            DateTimeOffset.UtcNow,
            null);

    private sealed class IdempotencyDatabase : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;

        private IdempotencyDatabase(SqliteConnection connection, FoodContext context)
        {
            _connection = connection;
            Context = context;
        }

        public FoodContext Context { get; }

        public FoodContext CreateAdditionalContext() => new(new DbContextOptionsBuilder<FoodContext>()
            .UseSqlite(_connection)
            .Options);

        public static async Task<IdempotencyDatabase> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
                .UseSqlite(connection)
                .Options);
            await context.Database.EnsureCreatedAsync();
            return new IdempotencyDatabase(connection, context);
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }
}
