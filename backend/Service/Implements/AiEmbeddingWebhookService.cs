using System.Net.Http.Json;
using FoodDelivery.Common.Options;
using FoodDelivery.Service.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FoodDelivery.Service.Implements
{
    public sealed class NoOpAiEmbeddingWebhookService : IAiEmbeddingWebhookService
    {
        public static readonly NoOpAiEmbeddingWebhookService Instance = new();

        public void NotifyProductUpserted(AiProductEmbeddingPayload payload) { }
        public void NotifyProductDeleted(Guid productId) { }
        public void NotifyCatalogBulkSynced(Guid restaurantId, int importedCount) { }
    }

    public sealed class AiEmbeddingWebhookService : IAiEmbeddingWebhookService
    {
        public const string HttpClientName = "AiServiceWebhook";
        private const string SecretHeaderName = "X-AI-Webhook-Secret";

        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IOptionsMonitor<AiWebhookOptions> _optionsMonitor;
        private readonly ILogger<AiEmbeddingWebhookService> _logger;

        public AiEmbeddingWebhookService(
            IHttpClientFactory httpClientFactory,
            IOptionsMonitor<AiWebhookOptions> optionsMonitor,
            ILogger<AiEmbeddingWebhookService> logger)
        {
            _httpClientFactory = httpClientFactory;
            _optionsMonitor = optionsMonitor;
            _logger = logger;
        }

        public void NotifyProductUpserted(AiProductEmbeddingPayload payload)
        {
            if (!TryGetConfiguredOptions(out var options))
                return;

            var body = new
            {
                id = payload.Id.ToString(),
                name = payload.Name,
                description = payload.Description ?? string.Empty,
                categoryName = payload.CategoryName ?? string.Empty,
                restaurantName = payload.RestaurantName ?? string.Empty,
                price = payload.Price,
                isAvailable = payload.IsAvailable
            };

            DispatchFireAndForget(
                options,
                HttpMethod.Post,
                "/api/ai/webhooks/products/upsert",
                body,
                $"upsert product {payload.Id}");
        }

        public void NotifyProductDeleted(Guid productId)
        {
            if (!TryGetConfiguredOptions(out var options))
                return;

            DispatchFireAndForget(
                options,
                HttpMethod.Delete,
                $"/api/ai/webhooks/products/{productId}",
                null,
                $"delete product {productId}");
        }

        public void NotifyCatalogBulkSynced(Guid restaurantId, int importedCount)
        {
            if (!TryGetConfiguredOptions(out var options))
                return;

            var body = new
            {
                restaurant_id = restaurantId.ToString(),
                imported_count = importedCount
            };

            DispatchFireAndForget(
                options,
                HttpMethod.Post,
                "/api/ai/webhooks/products/bulk-sync",
                body,
                $"bulk-sync restaurant {restaurantId} ({importedCount} items)");
        }

        private bool TryGetConfiguredOptions(out AiWebhookOptions options)
        {
            options = _optionsMonitor.CurrentValue;
            return options.Enabled
                && !string.IsNullOrWhiteSpace(options.BaseUrl)
                && !string.IsNullOrWhiteSpace(options.WebhookSecret);
        }

        private void DispatchFireAndForget(
            AiWebhookOptions options,
            HttpMethod method,
            string relativePath,
            object? body,
            string operationLabel)
        {
            var baseUrl = options.BaseUrl.Trim().TrimEnd('/');
            var secret = options.WebhookSecret.Trim();
            var timeoutSeconds = Math.Clamp(options.TimeoutSeconds, 1, 30);

            _ = Task.Run(async () =>
            {
                try
                {
                    var client = _httpClientFactory.CreateClient(HttpClientName);
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
                    using var request = new HttpRequestMessage(method, $"{baseUrl}{relativePath}");
                    request.Headers.Add(SecretHeaderName, secret);
                    if (body is not null)
                    {
                        request.Content = JsonContent.Create(body);
                    }

                    using var response = await client.SendAsync(request, cts.Token);
                    if (!response.IsSuccessStatusCode)
                    {
                        _logger.LogWarning(
                            "AI embedding webhook failed for {Operation}: HTTP {StatusCode}",
                            operationLabel,
                            (int)response.StatusCode);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(
                        ex,
                        "AI embedding webhook error for {Operation}. Periodic background sync will reconcile.",
                        operationLabel);
                }
            });
        }
    }
}
