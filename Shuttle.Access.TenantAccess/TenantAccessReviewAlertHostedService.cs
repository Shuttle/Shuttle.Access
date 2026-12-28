using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Shuttle.Access.TenantAccess;

public class TenantAccessReviewAlertHostedService(ILogger<TenantAccessReviewAlertHostedService> logger, IServiceScopeFactory serviceScopeFactory, TimeProvider? timeProvider = null) : BackgroundService
{
    public static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(StartDelay, _timeProvider, stoppingToken);

            while (true)
            {
                try
                {
                    await using var scope = serviceScopeFactory.CreateAsyncScope();

                    await scope.ServiceProvider.GetRequiredService<ITenantAccessReviewAlertService>().AlertAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "The overdue reviews of emergency access could not be determined; it will be tried again.");
                }

                await Task.Delay(Interval, _timeProvider, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // the application is stopping
        }
    }
}
