namespace Shuttle.Access.TenantAccess;

public enum TenantAccessAlert
{
    /// <summary>
    ///     Emergency access has been requested, and someone else has to decide on it.
    /// </summary>
    Requested = 1,

    /// <summary>
    ///     Emergency access is about to start.
    /// </summary>
    Started = 2,

    /// <summary>
    ///     Emergency access has not been reviewed in time.
    /// </summary>
    ReviewOverdue = 3
}
