namespace Shuttle.Access.Application;

/// <summary>
///     Ends access before it expires.  It is the only change that a person may also make directly, without an application.
/// </summary>
public class RevokeTenantAccess(Guid id, Guid? applicationIdentityId, Guid identityId, Guid auditTenantId, string auditIdentityName)
    : TenantAccessGrantMessage(id, applicationIdentityId, identityId, auditTenantId, auditIdentityName);
