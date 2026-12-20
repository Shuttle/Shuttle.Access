using Microsoft.Extensions.Options;
using Shuttle.Contract;

namespace Shuttle.Access.AspNetCore;

/// <summary>
///     In-memory, process-local; an entry is kept for <see cref="AccessAuthorizationOptions.RevokedSessionRetention" />,
///     by which time every access token of the session has expired.
/// </summary>
public class RevokedSessionStore(IOptions<AccessAuthorizationOptions> accessAuthorizationOptions, TimeProvider? timeProvider = null) : IRevokedSessionStore
{
    private readonly Lock _lock = new();
    private readonly AccessAuthorizationOptions _options = Guard.AgainstNull(Guard.AgainstNull(accessAuthorizationOptions).Value);
    private readonly Dictionary<Guid, DateTimeOffset> _revoked = new();
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private DateTimeOffset? _allRevokedAt;

    public bool IsRevoked(Guid sessionId, DateTimeOffset issuedAt)
    {
        var now = _timeProvider.GetUtcNow();

        lock (_lock)
        {
            if (_allRevokedAt.HasValue)
            {
                if (_allRevokedAt.Value.Add(_options.RevokedSessionRetention) < now)
                {
                    _allRevokedAt = null;
                }
                else if (issuedAt <= _allRevokedAt.Value)
                {
                    return true;
                }
            }

            if (!_revoked.TryGetValue(sessionId, out var expiresAt))
            {
                return false;
            }

            if (expiresAt > now)
            {
                return true;
            }

            _revoked.Remove(sessionId);

            return false;
        }
    }

    public void Revoke(Guid sessionId)
    {
        var now = _timeProvider.GetUtcNow();

        lock (_lock)
        {
            _revoked[sessionId] = now.Add(_options.RevokedSessionRetention);

            foreach (var key in _revoked.Where(item => item.Value <= now).Select(item => item.Key).ToList())
            {
                _revoked.Remove(key);
            }
        }
    }

    public void RevokeAll()
    {
        lock (_lock)
        {
            _allRevokedAt = _timeProvider.GetUtcNow();
            _revoked.Clear();
        }
    }
}
