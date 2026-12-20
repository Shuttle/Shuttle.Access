namespace Shuttle.Access.WebApi;

/// <summary>
///     Revokes the authorizations and tokens the authorization server issued to an identity, e.g. when its session is
///     deleted.
/// </summary>
public interface IAuthorizationRevocationService
{
    Task RevokeAsync(Guid identityId, CancellationToken cancellationToken = default);
}
