namespace Shuttle.Access;

public enum TenantAccessGrantType
{
    /// <summary>
    ///     Given by someone who belongs to the tenant.
    /// </summary>
    Tenant = 1,

    /// <summary>
    ///     Approved within the system tenant, for access that cannot wait for the tenant.  It has to be reviewed.
    /// </summary>
    Emergency = 2
}
