namespace FoodDelivery.Common.Options;

public sealed class AiWebhookOptions
{
    public const string SectionName = "AiService";

    public bool Enabled { get; set; } = true;
    public string BaseUrl { get; set; } = string.Empty;
    public string WebhookSecret { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 5;
}
