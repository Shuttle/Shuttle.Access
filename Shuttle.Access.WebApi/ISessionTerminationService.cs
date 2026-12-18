namespace Shuttle.Access.WebApi;

/// <summary>
///     Ends a session: removes it, evicts it from the cache, publishes `SessionDeleted` and revokes the authorizations
///     and tokens the authorization server issued for it.
/// </summary>
public interface ISessionTerminationService
{
    Task<bool> TerminateAsync(Guid sessionId, CancellationToken cancellationToken = default);
}
