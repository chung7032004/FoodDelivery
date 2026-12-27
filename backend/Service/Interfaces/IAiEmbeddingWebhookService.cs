namespace FoodDelivery.Service.Interfaces
{
    public sealed record AiProductEmbeddingPayload(
        Guid Id,
        string Name,
        string? Description,
        string? CategoryName,
        string? RestaurantName,
        decimal Price,
        bool IsAvailable);

    public interface IAiEmbeddingWebhookService
    {
        void NotifyProductUpserted(AiProductEmbeddingPayload payload);
        void NotifyProductDeleted(Guid productId);
        void NotifyCatalogBulkSynced(Guid restaurantId, int importedCount);
    }
}
