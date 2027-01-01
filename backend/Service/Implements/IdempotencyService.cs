using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FoodDelivery.Common;
using FoodDelivery.Entities;
using FoodDelivery.Service.Interfaces;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FoodDelivery.Service.Implements;

public sealed class IdempotencyService : IIdempotencyService
{
    public const int MaxKeyLength = 128;
    private static readonly TimeSpan DefaultTtl = TimeSpan.FromHours(24);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly FoodContext _context;
    private readonly ILogger<IdempotencyService>? _logger;

    public IdempotencyService(
        FoodContext context,
        ILogger<IdempotencyService>? logger = null)
    {
        _context = context;
        _logger = logger;
    }

    public async Task<Result<T>> ExecuteAsync<T>(
        Guid userId,
        string? rawIdempotencyKey,
        string endpoint,
        object requestPayload,
        Func<Task<Result<T>>> action,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawIdempotencyKey))
        {
            return await action();
        }

        var normalizedKey = rawIdempotencyKey.Trim();
        if (normalizedKey.Length > MaxKeyLength)
        {
            return HttpErrors.BadRequest<T>(
                "INVALID_IDEMPOTENCY_KEY",
                $"Idempotency-Key không được vượt quá {MaxKeyLength} ký tự.");
        }

        var requestHash = ComputeRequestHash(endpoint, requestPayload);
        var nowUtc = DateTime.UtcNow;

        var record = new IdempotencyRecord
        {
            UserId = userId,
            IdempotencyKey = normalizedKey,
            Endpoint = endpoint,
            RequestHash = requestHash,
            Status = IdempotencyRecordStatus.InProgress,
            CreatedAt = nowUtc,
            ExpiresAt = nowUtc.Add(DefaultTtl)
        };

        // Atomic lock-first insert: PostgreSQL unique index on (UserId, IdempotencyKey)
        // guarantees only ONE concurrent request wins when duplicates arrive simultaneously.
        _context.IdempotencyRecords.Add(record);
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            _context.Entry(record).State = EntityState.Detached;
            return await HandleExistingRecordAsync<T>(userId, normalizedKey, endpoint, requestHash, cancellationToken);
        }

        try
        {
            var result = await action();
            if (result.IsSuccess)
            {
                record.Status = IdempotencyRecordStatus.Completed;
                record.ResponseStatusCode = result.StatusCode;
                record.ResponseBodyJson = JsonSerializer.Serialize(result.Data, JsonOptions);
                record.CompletedAt = DateTime.UtcNow;
                await _context.SaveChangesAsync(cancellationToken);
            }
            else
            {
                await ReleaseInProgressRecordAsync(record, cancellationToken);
            }

            return result;
        }
        catch
        {
            await ReleaseInProgressRecordAsync(record, CancellationToken.None);
            throw;
        }
    }

    private async Task<Result<T>> HandleExistingRecordAsync<T>(
        Guid userId,
        string normalizedKey,
        string endpoint,
        string requestHash,
        CancellationToken cancellationToken)
    {
        var existing = await _context.IdempotencyRecords
            .AsNoTracking()
            .FirstOrDefaultAsync(
                r => r.UserId == userId && r.IdempotencyKey == normalizedKey,
                cancellationToken);

        if (existing is null)
        {
            return HttpErrors.Conflict<T>(
                "IDEMPOTENCY_IN_PROGRESS",
                "Yêu cầu trùng Idempotency-Key vừa thay đổi trạng thái. Vui lòng thử lại.");
        }

        if (!string.Equals(existing.Endpoint, endpoint, StringComparison.Ordinal)
            || !string.Equals(existing.RequestHash, requestHash, StringComparison.Ordinal))
        {
            return HttpErrors.Conflict<T>(
                "IDEMPOTENCY_KEY_CONFLICT",
                "Idempotency-Key này đã được sử dụng cho một yêu cầu khác.");
        }

        if (existing.Status == IdempotencyRecordStatus.InProgress)
        {
            return HttpErrors.Conflict<T>(
                "IDEMPOTENCY_IN_PROGRESS",
                "Yêu cầu với Idempotency-Key này đang được xử lý. Vui lòng chờ giây lát.");
        }

        if (!string.IsNullOrEmpty(existing.ResponseBodyJson))
        {
            try
            {
                var cachedData = JsonSerializer.Deserialize<T>(existing.ResponseBodyJson, JsonOptions);
                if (cachedData is not null)
                {
                    return Result<T>.Success(cachedData);
                }
            }
            catch (JsonException ex)
            {
                _logger?.LogWarning(ex, "Failed to deserialize cached idempotency response for key {Key}", normalizedKey);
            }
        }

        return HttpErrors.Conflict<T>(
            "IDEMPOTENCY_REPLAY_UNAVAILABLE",
            "Yêu cầu với Idempotency-Key này đã hoàn tất trước đó.");
    }

    private async Task ReleaseInProgressRecordAsync(
        IdempotencyRecord record,
        CancellationToken cancellationToken)
    {
        try
        {
            var entry = _context.Entry(record);
            if (entry.State == EntityState.Detached)
            {
                _context.IdempotencyRecords.Attach(record);
            }
            _context.IdempotencyRecords.Remove(record);
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Could not release failed in-progress idempotency record {RecordId}", record.Id);
        }
    }

    private static string ComputeRequestHash(string endpoint, object requestPayload)
    {
        var canonical = $"{endpoint}|{JsonSerializer.Serialize(requestPayload, JsonOptions)}";
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(hashBytes);
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        if (ex.InnerException is PostgresException pgEx && pgEx.SqlState == PostgresErrorCodes.UniqueViolation)
            return true;

        // Also supports SQLite in-memory tests (SQLITE_CONSTRAINT = 19, UNIQUE = 2067).
        var inner = ex.InnerException;
        if (inner is not null && inner.GetType().Name == "SqliteException")
        {
            var msg = inner.Message ?? string.Empty;
            if (msg.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
