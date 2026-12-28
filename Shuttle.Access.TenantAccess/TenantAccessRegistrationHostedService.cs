using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shuttle.Hopper;

namespace Shuttle.Access.TenantAccess;

/// <summary>
///     Registers the scopes, and the subscription if there is one, with Shuttle.Access.  Until then there is no access to other
///     tenants, or no messages, but everything else works in the meantime.
/// </summary>
public class TenantAccessRegistrationHostedService(ILogger<TenantAccessRegistrationHostedService> logger, IServiceScopeFactory serviceScopeFactory, IOptions<TenantAccessApplicationOptions> tenantAccessApplicationOptions, IOptions<HopperOptions> hopperOptions, TimeProvider? timeProvider = null) : BackgroundService
{
    public static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(30);

    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // does not hold up the start of the application
        await Task.Yield();

        var messageTypes = tenantAccessApplicationOptions.Value.MessageTypes;

        // independent of each other, since they require different permissions
        await Task.WhenAll(
            RegisterAsync("scopes", (client, cancellationToken) => client.RegisterScopesAsync(cancellationToken), stoppingToken),
            messageTypes.Count == 0
                ? Task.CompletedTask
                : RegisterAsync("subscription", (client, cancellationToken) => client.RegisterSubscriptionAsync(GetInboxWorkTransportUri(), messageTypes, cancellationToken), stoppingToken));
    }

    private string GetInboxWorkTransportUri()
    {
        return hopperOptions.Value.Inbox.WorkTransportUri?.OriginalString ?? throw new InvalidOperationException($"Missing setting `{HopperOptions.SectionName}:Inbox:WorkTransportUri`.");
    }

    private async Task RegisterAsync(string name, Func<ITenantAccessClient, CancellationToken, Task> registerAsync, CancellationToken stoppingToken)
    {
        try
        {
            while (true)
            {
                try
                {
                    await using var scope = serviceScopeFactory.CreateAsyncScope();

                    await registerAsync(scope.ServiceProvider.GetRequiredService<ITenantAccessClient>(), stoppingToken);

                    return;
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "The {Registration} for tenant access could not be registered with Shuttle.Access; it will be tried again.", name);
                }

                await Task.Delay(RetryInterval, _timeProvider, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // the application is stopping
        }
    }
}
