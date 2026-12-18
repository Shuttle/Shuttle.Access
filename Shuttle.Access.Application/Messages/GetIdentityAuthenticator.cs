using Shuttle.Contract;

namespace Shuttle.Access.Application;

public class GetIdentityAuthenticator(Guid identityId)
{
    public Guid IdentityId { get; } = Guard.AgainstEmpty(identityId);
    public DateTimeOffset? RegisteredAt { get; private set; }
    public int RecoveryCodesRemaining { get; private set; }

    public void Assign(DateTimeOffset? registeredAt, int recoveryCodesRemaining)
    {
        RegisteredAt = registeredAt;
        RecoveryCodesRemaining = recoveryCodesRemaining;
    }
}
