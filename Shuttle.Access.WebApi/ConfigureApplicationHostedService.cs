using Microsoft.Extensions.Options;
using Shuttle.Access.Application;
using Shuttle.Mediator;

namespace Shuttle.Access.WebApi;

/// <summary>
///     Registers what the application requires, e.g. its permissions.  This is only possible once every projection is up to
///     date.  When that is not the case, such as after an upgrade that adds a projection, it is repeated in the background so
///     that the web API can start in the meantime.
/// </summary>
public class ConfigureApplicationHostedService(IOptions<ApiOptions> apiOptions, IServiceScopeFactory serviceScopeFactory, ILogger<ConfigureApplicationHostedService> logger, TimeProvider? timeProvider = null) : IHostedService, IDisposable
{
    // the same as that of the server
    public static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(5);

    private readonly CancellationTokenSource _stopping = new();
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private Task _retrying = Task.CompletedTask;

    public void Dispose()
    {
        _stopping.Cancel();
        _stopping.Dispose();
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        // a failure of the first attempt prevents the application from starting
        if (await ConfigureAsync(cancellationToken))
        {
            return;
        }

        logger.LogInformation("The application will be configured in the background, since the projections are not up to date.");

        _retrying = RetryAsync(_stopping.Token);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _stopping.CancelAsync();

        await _retrying.WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    private async Task<bool> ConfigureAsync(CancellationToken cancellationToken)
    {
        await using var scope = serviceScopeFactory.CreateAsyncScope();

        var configureApplication = new ConfigureApplication(apiOptions.Value.ConfigureApplicationTimeout);

        await scope.ServiceProvider.GetRequiredService<IMediator>().SendAsync(configureApplication, cancellationToken);

        return !configureApplication.ShouldRetry;
    }

    private async Task RetryAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            await Task.Delay(RetryInterval, _timeProvider, cancellationToken);

            try
            {
                if (await ConfigureAsync(cancellationToken))
                {
                    logger.LogInformation("The application has been configured.");

                    return;
                }
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(ex, "The application could not be configured.  It will be attempted again.");
            }
        }
    }
}
