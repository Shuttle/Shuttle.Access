namespace Shuttle.Access.Application;

/// <summary>
///     Whoever requested emergency access starts it without approval.
/// </summary>
public class ActivateEmergencyTenantAccess(Guid id, Guid applicationIdentityId, Guid identityId, Guid auditTenantId, string auditIdentityName)
    : TenantAccessGrantMessage(id, applicationIdentityId, identityId, auditTenantId, auditIdentityName);
