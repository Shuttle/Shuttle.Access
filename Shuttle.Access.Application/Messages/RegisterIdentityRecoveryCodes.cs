using Shuttle.Contract;

namespace Shuttle.Access.Application;

/// <summary>
///     Replaces the identity's recovery codes (all unused codes become invalid).
/// </summary>
public class RegisterIdentityRecoveryCodes(Guid identityId, IEnumerable<string> recoveryCodeHashes, Guid auditTenantId, string auditIdentityName) : IAuditInformation
{
    public Guid AuditTenantId { get; } = Guard.AgainstEmpty(auditTenantId);
    public string AuditIdentityName { get; } = Guard.AgainstEmpty(auditIdentityName);
    public Guid IdentityId { get; } = Guard.AgainstEmpty(identityId);
    public List<string> RecoveryCodeHashes { get; } = Guard.AgainstNull(recoveryCodeHashes).ToList();
}
