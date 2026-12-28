namespace Shuttle.Access.Application;

/// <summary>
///     The tenant may be told about the emergency access from now on.
/// </summary>
public class ReleaseTenantAccessNotification(Guid id, Guid applicationIdentityId, Guid identityId, Guid auditTenantId, string auditIdentityName)
    : TenantAccessGrantMessage(id, applicationIdentityId, identityId, auditTenantId, auditIdentityName);
