using Shuttle.Contract;

namespace Shuttle.Access.Application;

/// <summary>
///     Registers the scopes of one application, for the identity of that application.
/// </summary>
public class RegisterTenantAccessScopes(Guid applicationIdentityId, IReadOnlyCollection<TenantAccessScopeRegistration> scopes, Guid auditTenantId, string auditIdentityName)
    : IAuditInformation
{
    public Guid ApplicationIdentityId { get; } = Guard.AgainstEmpty(applicationIdentityId);
    public IReadOnlyCollection<TenantAccessScopeRegistration> Scopes { get; } = Guard.AgainstNull(scopes);
    public Guid AuditTenantId { get; } = Guard.AgainstEmpty(auditTenantId);
    public string AuditIdentityName { get; } = Guard.AgainstEmpty(auditIdentityName);
}
