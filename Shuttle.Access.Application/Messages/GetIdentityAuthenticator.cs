using Shuttle.Contract;

namespace Shuttle.Access.Application;

public class GetIdentityAuthenticator(Guid identityId)
{
    public Guid IdentityId { get; } = Guard.AgainstEmpty(identityId);
    public DateTimeOffset? RegisteredAt { get; private set; }
    public int RecoveryCodesRemaining { get; private set; }

    /// <summary>
    ///     Whether the identity may sign in with a password, of which the authenticator is the second factor.
    /// </summary>
    public bool PasswordSignInAllowed { get; private set; }

    public void Assign(DateTimeOffset? registeredAt, int recoveryCodesRemaining, bool passwordSignInAllowed)
    {
        RegisteredAt = registeredAt;
        RecoveryCodesRemaining = recoveryCodesRemaining;
        PasswordSignInAllowed = passwordSignInAllowed;
    }
}
