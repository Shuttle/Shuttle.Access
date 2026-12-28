namespace Shuttle.Access;

/// <summary>
///     What an application is about to do with the data of a tenant.
/// </summary>
public enum TenantAccessType
{
    Read = 1,
    Write = 2,

    /// <summary>
    ///     Never available, whatever has been granted.
    /// </summary>
    Prohibited = 3
}
