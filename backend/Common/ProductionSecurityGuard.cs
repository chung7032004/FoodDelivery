using Microsoft.AspNetCore.Http;

namespace FoodDelivery.Common;

public static class ProductionSecurityGuard
{
    public const int MinimumTokenSecretKeyLength = 32;
    private const string DevelopmentFallbackSecretKey = "dev_only_fallback_secret_key_for_local_food_delivery_32chars";

    public static string ResolveTokenSecretKey(
        string? configuredSecret,
        bool isDevelopment,
        bool isDesignTime = false)
    {
        if (!string.IsNullOrWhiteSpace(configuredSecret)
            && configuredSecret.Trim().Length >= MinimumTokenSecretKeyLength)
        {
            return configuredSecret;
        }

        if (!isDevelopment && !isDesignTime)
        {
            throw new InvalidOperationException(
                $"TokenSecretKey is missing or shorter than {MinimumTokenSecretKeyLength} characters in non-Development environment. " +
                "Configure a strong TokenSecretKey in environment variables or secret file before starting the application.");
        }

        return string.IsNullOrWhiteSpace(configuredSecret)
            ? DevelopmentFallbackSecretKey
            : configuredSecret;
    }

    public static void ApplySecurityHeaders(IHeaderDictionary headers)
    {
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    }
}
