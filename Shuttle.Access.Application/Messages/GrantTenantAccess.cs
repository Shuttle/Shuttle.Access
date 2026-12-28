using Shuttle.Contract;

namespace Shuttle.Access.Application;

/// <summary>
///     Someone who belongs to the tenant gives access without a request.
/// </summary>
public class GrantTenantAccess(Guid id, Guid applicationIdentityId, Guid identityId, Guid tenantId, TenantAccessDetails details, Guid auditTenantId, string auditIdentityName)
    : TenantAccessGrantMessage(id, applicationIdentityId, identityId, auditTenantId, auditIdentityName)
{
    public Guid TenantId { get; } = tenantId;
    public TenantAccessDetails Details { get; } = Guard.AgainstNull(details);
}
