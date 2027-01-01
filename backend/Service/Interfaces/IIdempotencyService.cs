using FoodDelivery.Common;

namespace FoodDelivery.Service.Interfaces;

public interface IIdempotencyService
{
    Task<Result<T>> ExecuteAsync<T>(
        Guid userId,
        string? rawIdempotencyKey,
        string endpoint,
        object requestPayload,
        Func<Task<Result<T>>> action,
        CancellationToken cancellationToken = default);
}
