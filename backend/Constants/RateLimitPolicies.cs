using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;

namespace FoodDelivery.Constants;

public static class RateLimitPolicies
{
    public const string AuthLogin = "AuthLogin";
    public const string AuthRegister = "AuthRegister";
    public const string AuthOtp = "AuthOtp";

    public const int AuthLoginPermitLimit = 10;
    public const int AuthRegisterPermitLimit = 5;
    public const int AuthOtpPermitLimit = 3;
    public const int WindowMinutes = 1;
    public const int SegmentsPerWindow = 6;

    public static string ResolveClientIp(HttpContext httpContext)
    {
        var remoteIp = httpContext.Connection.RemoteIpAddress;
        if (remoteIp is null)
            return "unknown";

        if (remoteIp.IsIPv4MappedToIPv6)
            remoteIp = remoteIp.MapToIPv4();

        return remoteIp.ToString();
    }

    public static SlidingWindowRateLimiterOptions CreateSlidingWindowOptions(int permitLimit) => new()
    {
        PermitLimit = permitLimit,
        Window = TimeSpan.FromMinutes(WindowMinutes),
        SegmentsPerWindow = SegmentsPerWindow,
        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
        QueueLimit = 0,
        AutoReplenishment = true
    };
}
