using FoodDelivery.Common;
using Microsoft.AspNetCore.Http;

namespace FoodDelivery.Tests;

public class ProductionSecurityTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("short_secret_under_32_chars")]
    public void ResolveTokenSecretKey_ThrowsInProductionWhenMissingOrTooShort(string? secret)
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            ProductionSecurityGuard.ResolveTokenSecretKey(
                secret,
                isDevelopment: false,
                isDesignTime: false));

        Assert.Contains("32", ex.Message);
    }

    [Fact]
    public void ResolveTokenSecretKey_ReturnsConfiguredKeyInProductionWhenAtLeast32Chars()
    {
        var validSecret = new string('A', 32);

        var resolved = ProductionSecurityGuard.ResolveTokenSecretKey(
            validSecret,
            isDevelopment: false,
            isDesignTime: false);

        Assert.Equal(validSecret, resolved);
    }

    [Fact]
    public void ResolveTokenSecretKey_AllowsFallbackOnlyInDevelopmentOrDesignTime()
    {
        var devKey = ProductionSecurityGuard.ResolveTokenSecretKey(null, isDevelopment: true);
        var efKey = ProductionSecurityGuard.ResolveTokenSecretKey(null, isDevelopment: false, isDesignTime: true);

        Assert.True(devKey.Length >= ProductionSecurityGuard.MinimumTokenSecretKeyLength);
        Assert.True(efKey.Length >= ProductionSecurityGuard.MinimumTokenSecretKeyLength);
    }

    [Fact]
    public void ApplySecurityHeaders_SetsRequiredHardeningHeaders()
    {
        var context = new DefaultHttpContext();

        ProductionSecurityGuard.ApplySecurityHeaders(context.Response.Headers);

        Assert.Equal("nosniff", context.Response.Headers["X-Content-Type-Options"].ToString());
        Assert.Equal("DENY", context.Response.Headers["X-Frame-Options"].ToString());
        Assert.Equal("strict-origin-when-cross-origin", context.Response.Headers["Referrer-Policy"].ToString());
    }
}
