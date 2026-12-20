using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;

namespace Shuttle.Access.WebApi;

/// <summary>
///     Periodically prunes expired and revoked tokens and authorizations.  Pruning is idempotent, so it is harmless for
///     several instances to run it.
/// </summary>
public class TokenPruningHostedService(IServiceScopeFactory serviceScopeFactory, IOptions<AuthorizationServerOptions> authorizationServerOptions, TimeProvider timeProvider, ILogger<TokenPruningHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var options = authorizationServerOptions.Value;

        if (options.PruneInterval <= TimeSpan.Zero)
        {
            return;
        }

        using var timer = new PeriodicTimer(options.PruneInterval, timeProvider);

        do
        {
            try
            {
                await using var scope = serviceScopeFactory.CreateAsyncScope();

                var threshold = timeProvider.GetUtcNow().Subtract(options.PruneAfter);

                var tokens = await scope.ServiceProvider.GetRequiredService<IOpenIddictTokenManager>().PruneAsync(threshold, stoppingToken);
                var authorizations = await scope.ServiceProvider.GetRequiredService<IOpenIddictAuthorizationManager>().PruneAsync(threshold, stoppingToken);

                logger.LogDebug("Pruned {Tokens} token(s) and {Authorizations} authorization(s) older than {Threshold}.", tokens, authorizations, threshold);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Could not prune tokens and authorizations.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
