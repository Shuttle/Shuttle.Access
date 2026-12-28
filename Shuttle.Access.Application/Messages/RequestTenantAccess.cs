using Shuttle.Contract;

namespace Shuttle.Access.Application;

/// <summary>
///     Asks the tenant for access.
/// </summary>
public class RequestTenantAccess(Guid id, Guid applicationIdentityId, Guid identityId, Guid tenantId, TenantAccessDetails details, Guid auditTenantId, string auditIdentityName)
    : TenantAccessGrantMessage(id, applicationIdentityId, identityId, auditTenantId, auditIdentityName)
{
    public Guid TenantId { get; } = tenantId;
    public TenantAccessDetails Details { get; } = Guard.AgainstNull(details);
}
