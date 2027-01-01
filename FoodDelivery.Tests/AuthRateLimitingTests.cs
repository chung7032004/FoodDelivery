using System.Net;
using System.Reflection;
using System.Threading.RateLimiting;
using FoodDelivery.Constants;
using FoodDelivery.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;

namespace FoodDelivery.Tests;

public class AuthRateLimitingTests
{
    [Theory]
    [InlineData(nameof(AuthController.Login), RateLimitPolicies.AuthLogin)]
    [InlineData(nameof(AuthController.Register), RateLimitPolicies.AuthRegister)]
    [InlineData(nameof(AuthController.SendOtp), RateLimitPolicies.AuthOtp)]
    [InlineData(nameof(AuthController.ResetPassword), RateLimitPolicies.AuthOtp)]
    public void AuthEndpoints_HaveExpectedEnableRateLimitingPolicy(string actionName, string expectedPolicy)
    {
        var method = typeof(AuthController).GetMethod(actionName, BindingFlags.Public | BindingFlags.Instance);
        Assert.NotNull(method);

        var attribute = method!.GetCustomAttribute<EnableRateLimitingAttribute>();
        Assert.NotNull(attribute);
        Assert.Equal(expectedPolicy, attribute!.PolicyName);
    }

    [Fact]
    public void ResolveClientIp_NormalizesIpv4MappedIpv6AndHandlesMissingIp()
    {
        var mappedContext = new DefaultHttpContext();
        mappedContext.Connection.RemoteIpAddress = IPAddress.Parse("127.0.0.1").MapToIPv6();
        Assert.Equal("127.0.0.1", RateLimitPolicies.ResolveClientIp(mappedContext));

        var missingContext = new DefaultHttpContext();
        Assert.Equal("unknown", RateLimitPolicies.ResolveClientIp(missingContext));
    }

    [Fact]
    public void SlidingWindowPolicy_RejectsRequestImmediatelyAfterPermitLimit()
    {
        using var limiter = new SlidingWindowRateLimiter(
            RateLimitPolicies.CreateSlidingWindowOptions(RateLimitPolicies.AuthOtpPermitLimit));

        for (var i = 0; i < RateLimitPolicies.AuthOtpPermitLimit; i++)
        {
            using var lease = limiter.AttemptAcquire(1);
            Assert.True(lease.IsAcquired);
        }

        using var rejectedLease = limiter.AttemptAcquire(1);
        Assert.False(rejectedLease.IsAcquired);
        if (rejectedLease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            Assert.True(retryAfter >= TimeSpan.Zero);
        }
    }
}
