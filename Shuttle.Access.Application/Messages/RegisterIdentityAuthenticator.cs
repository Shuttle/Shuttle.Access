using Shuttle.Contract;

namespace Shuttle.Access.Application;

/// <summary>
///     Registers an authenticator app (its encrypted shared secret) and the hashes of its recovery codes.
/// </summary>
public class RegisterIdentityAuthenticator(Guid identityId, string protectedSecret, IEnumerable<string> recoveryCodeHashes, long verifiedTimeStep, Guid auditTenantId, string auditIdentityName) : IAuditInformation
{
    /// <summary>
    ///     The time step of the code that confirmed the registration, which may then not be used to sign in.
    /// </summary>
    public long VerifiedTimeStep { get; } = verifiedTimeStep;

    public Guid AuditTenantId { get; } = Guard.AgainstEmpty(auditTenantId);
    public string AuditIdentityName { get; } = Guard.AgainstEmpty(auditIdentityName);
    public Guid IdentityId { get; } = Guard.AgainstEmpty(identityId);
    public string ProtectedSecret { get; } = Guard.AgainstEmpty(protectedSecret);
    public List<string> RecoveryCodeHashes { get; } = Guard.AgainstNull(recoveryCodeHashes).ToList();
}
