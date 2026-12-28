using Shuttle.Contract;

namespace Shuttle.Access.Application;

/// <param name="id">The id of the grant.</param>
/// <param name="applicationIdentityId">
///     The identity of the application that acts for someone, or <c>null</c> when the person acts directly.
/// </param>
/// <param name="identityId">The identity of the person.</param>
/// <param name="auditTenantId">The tenant of the session.</param>
/// <param name="auditIdentityName">The identity name of the session, which is that of the application when it acts for someone.</param>
public abstract class TenantAccessGrantMessage(Guid id, Guid? applicationIdentityId, Guid identityId, Guid auditTenantId, string auditIdentityName)
    : IAuditInformation
{
    public Guid Id { get; } = Guard.AgainstEmpty(id);
    public Guid? ApplicationIdentityId { get; } = applicationIdentityId;
    public Guid IdentityId { get; } = identityId;
    public Guid AuditTenantId { get; } = Guard.AgainstEmpty(auditTenantId);
    public string AuditIdentityName { get; } = Guard.AgainstEmpty(auditIdentityName);
}
