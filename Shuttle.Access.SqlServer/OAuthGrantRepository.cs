using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shuttle.Contract;
using Shuttle.OAuth;

namespace Shuttle.Access.SqlServer;

/// <summary>
///     Persists upstream OAuth grants in `access.OAuthGrant` so that the callback may be handled by any instance.  A
///     grant may be retrieved exactly once: <see cref="GetAsync" /> deletes it, and an expired or already consumed
///     grant is reported as not found.
/// </summary>
/// <remarks>
///     `IOAuthService` is a singleton, so this repository is one as well and opens its own scope per call.
/// </remarks>
public class OAuthGrantRepository(IServiceScopeFactory serviceScopeFactory, IOptions<AccessSqlServerOptions> accessSqlServerOptions, TimeProvider? timeProvider = null) : IOAuthGrantRepository
{
    private readonly AccessSqlServerOptions _accessSqlServerOptions = Guard.AgainstNull(Guard.AgainstNull(accessSqlServerOptions).Value);
    private readonly IServiceScopeFactory _serviceScopeFactory = Guard.AgainstNull(serviceScopeFactory);
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<OAuthGrant> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var scope = _serviceScopeFactory.CreateAsyncScope();

        var dbContext = scope.ServiceProvider.GetRequiredService<AccessDbContext>();

        var model = await dbContext.OAuthGrants.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

        // deleting is what claims the grant: when two requests race for the same grant only one deletes the row
        var claimed = model != null && await dbContext.OAuthGrants.Where(item => item.Id == id).ExecuteDeleteAsync(cancellationToken) == 1;

        if (model == null || !claimed || model.ExpiryDate <= _timeProvider.GetUtcNow())
        {
            throw new OAuthException($"OAuth grant with id '{id}' could not be found, has expired, or has already been used.");
        }

        var grant = new OAuthGrant(model.Id, model.ProviderName, JsonSerializer.Deserialize<Dictionary<string, string>>(model.Data) ?? new Dictionary<string, string>());

        if (!string.IsNullOrEmpty(model.CodeChallenge) && !string.IsNullOrEmpty(model.CodeVerifier))
        {
            grant.WithCodeChallenge(model.CodeChallenge, model.CodeVerifier);
        }

        return grant;
    }

    public async Task SaveAsync(OAuthGrant grant, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(grant);

        await using var scope = _serviceScopeFactory.CreateAsyncScope();

        var dbContext = scope.ServiceProvider.GetRequiredService<AccessDbContext>();
        var now = _timeProvider.GetUtcNow();

        // housekeeping: grants that were never redeemed
        await dbContext.OAuthGrants.Where(item => item.ExpiryDate <= now).ExecuteDeleteAsync(cancellationToken);

        dbContext.OAuthGrants.Add(new()
        {
            Id = grant.Id,
            ProviderName = grant.ProviderName,
            Data = JsonSerializer.Serialize(grant.Data),
            CodeChallenge = grant.CodeChallenge,
            CodeVerifier = grant.CodeVerifier,
            DateRegistered = now,
            ExpiryDate = now.Add(_accessSqlServerOptions.OAuthGrantLifetime)
        });

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
