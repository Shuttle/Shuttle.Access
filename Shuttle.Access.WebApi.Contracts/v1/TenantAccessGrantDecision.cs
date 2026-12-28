namespace Shuttle.Access.WebApi.Contracts.v1;

/// <summary>
///     States for whom the application is acting: to decline, activate or revoke access, or to release a notification.
/// </summary>
public class TenantAccessGrantDecision
{
    /// <summary>
    ///     The identity of the person on whose behalf the application is acting.  It can only be left out to revoke access as
    ///     the identity of the session, which requires the `access://tenant-access-grants/manage` permission.
    /// </summary>
    public Guid? IdentityId { get; set; }
}
