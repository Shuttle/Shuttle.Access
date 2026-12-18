using OpenIddict.Abstractions;
using Shuttle.Contract;

namespace Shuttle.Access.WebApi;

/// <summary>
///     Every token carries the identity id as its subject and the identity holds a single session, so revoking by
///     subject ends everything that was issued for the session.
/// </summary>
public class AuthorizationRevocationService(IOpenIddictAuthorizationManager authorizationManager, IOpenIddictTokenManager tokenManager) : IAuthorizationRevocationService
{
    public async Task RevokeAsync(Guid identityId, CancellationToken cancellationToken = default)
    {
        var subject = Guard.AgainstEmpty(identityId).ToString("D");

        await Guard.AgainstNull(authorizationManager).RevokeBySubjectAsync(subject, cancellationToken);
        await Guard.AgainstNull(tokenManager).RevokeBySubjectAsync(subject, cancellationToken);
    }
}

/// <summary>
///     Used while the authorization server is disabled, so there is nothing to revoke.
/// </summary>
public class NullAuthorizationRevocationService : IAuthorizationRevocationService
{
    public Task RevokeAsync(Guid identityId, CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }
}
