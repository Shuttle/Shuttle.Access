namespace Shuttle.Access.Application;

/// <summary>
///     Approves a request.  Whatever is not specified is as it was requested.
/// </summary>
public class ApproveTenantAccess(Guid id, Guid applicationIdentityId, Guid identityId, IReadOnlyCollection<string>? scopes, bool? isWriteAllowed, int? durationHours, Guid auditTenantId, string auditIdentityName)
    : TenantAccessGrantMessage(id, applicationIdentityId, identityId, auditTenantId, auditIdentityName)
{
    public IReadOnlyCollection<string>? Scopes { get; } = scopes;
    public bool? IsWriteAllowed { get; } = isWriteAllowed;
    public int? DurationHours { get; } = durationHours;
}
