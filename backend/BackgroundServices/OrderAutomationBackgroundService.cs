using FoodDelivery.Common.Options;
using FoodDelivery.Service.Interfaces;
using Microsoft.Extensions.Options;

namespace FoodDelivery.BackgroundServices;

public sealed class OrderAutomationBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly OrderAutomationOptions _options;
    private readonly ILogger<OrderAutomationBackgroundService> _logger;

    public OrderAutomationBackgroundService(
        IServiceScopeFactory scopeFactory,
        IOptions<OrderAutomationOptions> options,
        ILogger<OrderAutomationBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("OrderAutomationBackgroundService is disabled by configuration.");
            return;
        }

        var interval = TimeSpan.FromSeconds(Math.Clamp(_options.PollingIntervalSeconds, 5, 300));
        _logger.LogInformation(
            "OrderAutomationBackgroundService started (interval={Interval}s, vnpayTimeout={VnPayMin}m, offerTimeout={OfferSec}s, dispatchTimeout={DispatchMin}m).",
            interval.TotalSeconds,
            _options.VnPayPaymentTimeoutMinutes,
            _options.OfferTimeoutSeconds,
            _options.DispatchTimeoutMinutes);

        using var timer = new PeriodicTimer(interval);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await timer.WaitForNextTickAsync(stoppingToken))
                    break;

                await using var scope = _scopeFactory.CreateAsyncScope();
                var automation = scope.ServiceProvider.GetRequiredService<IOrderAutomationService>();
                var summary = await automation.RunCycleAsync(DateTime.UtcNow, stoppingToken);

                if (summary.ExpiredVnPayCancelledCount > 0
                    || summary.OffersSentCount > 0
                    || summary.ExpiredOffersRolledOverCount > 0
                    || summary.DispatchTimedOutCount > 0)
                {
                    _logger.LogInformation(
                        "OrderAutomation cycle completed: expiredVnPayCancelled={Cancelled}, offersSent={Offers}, offersRolledOver={RolledOver}, dispatchTimedOut={TimedOut}",
                        summary.ExpiredVnPayCancelledCount,
                        summary.OffersSentCount,
                        summary.ExpiredOffersRolledOverCount,
                        summary.DispatchTimedOutCount);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled error during OrderAutomationBackgroundService cycle.");
            }
        }
    }
}
