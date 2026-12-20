using System.Globalization;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using Shuttle.Contract;

namespace Shuttle.Access;

/// <summary>
///     <see cref="IDistributedCache" />-backed lockout.  Register a shared cache (SQL Server, Redis) when more than one
///     instance authenticates; the default in-memory cache only locks out per instance.  Counting is best-effort and is
///     not atomic across instances.
/// </summary>
public class SignInLockout(IOptions<AccessOptions> accessOptions, IDistributedCache distributedCache, TimeProvider? timeProvider = null) : ISignInLockout
{
    private const string KeyPrefix = "shuttle-access:sign-in-lockout:";

    public async Task<bool> IsLockedOutAsync(string identityName, CancellationToken cancellationToken = default)
    {
        var state = await GetStateAsync(identityName, cancellationToken);

        return state.LockedUntil.HasValue && state.LockedUntil.Value > GetNow();
    }

    public async Task RegisterFailureAsync(string identityName, CancellationToken cancellationToken = default)
    {
        var options = Guard.AgainstNull(Guard.AgainstNull(accessOptions).Value);
        var state = await GetStateAsync(identityName, cancellationToken);
        var now = GetNow();

        if (state.LockedUntil.HasValue && state.LockedUntil.Value <= now)
        {
            state = new(0, null);
        }

        var failures = state.Failures + 1;
        var lockedUntil = failures >= options.SignInMaxFailedAttempts ? now.Add(options.SignInLockoutDuration) : state.LockedUntil;

        await Guard.AgainstNull(distributedCache).SetStringAsync(
            GetKey(identityName),
            $"{failures}|{(lockedUntil.HasValue ? lockedUntil.Value.UtcTicks.ToString(CultureInfo.InvariantCulture) : string.Empty)}",
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = options.SignInLockoutDuration },
            cancellationToken);
    }

    public async Task ResetAsync(string identityName, CancellationToken cancellationToken = default)
    {
        await Guard.AgainstNull(distributedCache).RemoveAsync(GetKey(identityName), cancellationToken);
    }

    private static string GetKey(string identityName)
    {
        return $"{KeyPrefix}{Guard.AgainstEmpty(identityName).Trim().ToLowerInvariant()}";
    }

    private DateTimeOffset GetNow()
    {
        return (timeProvider ?? TimeProvider.System).GetUtcNow();
    }

    private async Task<(int Failures, DateTimeOffset? LockedUntil)> GetStateAsync(string identityName, CancellationToken cancellationToken)
    {
        var value = await Guard.AgainstNull(distributedCache).GetStringAsync(GetKey(identityName), cancellationToken);

        if (string.IsNullOrEmpty(value))
        {
            return (0, null);
        }

        var parts = value.Split('|');

        var failures = parts.Length > 0 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) ? count : 0;
        DateTimeOffset? lockedUntil = parts.Length > 1 && long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var ticks)
            ? new DateTimeOffset(ticks, TimeSpan.Zero)
            : null;

        return (failures, lockedUntil);
    }
}
