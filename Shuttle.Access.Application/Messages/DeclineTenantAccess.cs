namespace Shuttle.Access.Application;

/// <summary>
///     Declines a request.
/// </summary>
public class DeclineTenantAccess(Guid id, Guid applicationIdentityId, Guid identityId, Guid auditTenantId, string auditIdentityName)
    : TenantAccessGrantMessage(id, applicationIdentityId, identityId, auditTenantId, auditIdentityName);
