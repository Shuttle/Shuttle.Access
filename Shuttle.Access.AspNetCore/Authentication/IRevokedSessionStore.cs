namespace Shuttle.Access.AspNetCore;

/// <summary>
///     Remembers the sessions Shuttle.Access has deleted, so that a locally validated access token of such a session is
///     refused at once rather than when it expires.
/// </summary>
public interface IRevokedSessionStore
{
    bool IsRevoked(Guid sessionId, DateTimeOffset issuedAt);
    void Revoke(Guid sessionId);

    /// <summary>
    ///     Every session was deleted: refuses every token issued before now.
    /// </summary>
    void RevokeAll();
}
