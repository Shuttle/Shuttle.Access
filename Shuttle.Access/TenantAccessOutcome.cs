namespace Shuttle.Access;

/// <summary>
///     The values are persisted, so they may not be changed.
/// </summary>
public enum TenantAccessOutcome
{
    Allowed = 1,
    Denied = 2,

    /// <summary>
    ///     The access takes place without the required grant, since the application does not enforce the grants yet.
    /// </summary>
    AllowedWithoutGrant = 3
}
