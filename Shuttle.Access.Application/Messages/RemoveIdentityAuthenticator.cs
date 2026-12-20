using Shuttle.Contract;

namespace Shuttle.Access.Application;

public class RemoveIdentityAuthenticator(Guid identityId, Guid auditTenantId, string auditIdentityName) : IAuditInformation
{
    public Guid AuditTenantId { get; } = Guard.AgainstEmpty(auditTenantId);
    public string AuditIdentityName { get; } = Guard.AgainstEmpty(auditIdentityName);
    public Guid IdentityId { get; } = Guard.AgainstEmpty(identityId);

    /// <summary>
    ///     Whether the identity had an authenticator to remove.
    /// </summary>
    public bool Removed { get; private set; }

    public void MarkRemoved()
    {
        Removed = true;
    }
}
