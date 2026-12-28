namespace Shuttle.Access.TenantAccess;

public enum TenantAccessMode
{
    /// <summary>
    ///     Access to another tenant without the required grant is refused.
    /// </summary>
    Enforced = 0,

    /// <summary>
    ///     Access is allowed, and logged as <see cref="TenantAccessOutcome.AllowedWithoutGrant" />, to introduce grants
    ///     gradually.  This includes what has been declared as <see cref="TenantAccessType.Prohibited" />.
    /// </summary>
    LogOnly = 1
}
