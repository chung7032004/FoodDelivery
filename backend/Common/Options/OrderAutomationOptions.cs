namespace FoodDelivery.Common.Options;

public sealed class OrderAutomationOptions
{
    public const string SectionName = "OrderAutomation";

    public bool Enabled { get; set; } = true;
    public int PollingIntervalSeconds { get; set; } = 10;
    public int VnPayPaymentTimeoutMinutes { get; set; } = 15;
    public int OfferStartDelaySeconds { get; set; } = 5;
    public int OfferTimeoutSeconds { get; set; } = 30;
    public int DispatchTimeoutMinutes { get; set; } = 20;
}
