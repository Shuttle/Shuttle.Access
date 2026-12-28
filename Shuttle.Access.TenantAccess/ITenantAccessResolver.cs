namespace Shuttle.Access.TenantAccess;

/// <summary>
///     Determines which tenant's data an endpoint may use.  An endpoint that does not call it is not protected, whatever it
///     declares.
/// </summary>
public interface ITenantAccessResolver
{
    /// <summary>
    ///     Returns the requested tenant when the session is in the system tenant; else always the session tenant.  The session
    ///     tenant is also used when no tenant is requested.  A <see cref="TenantAccessGrantRequiredException" /> is thrown when
    ///     the requested tenant has not given the access that is required, and a <see cref="TenantAccessUnavailableException" />
    ///     when that cannot be determined.
    /// </summary>
    Task<Guid> ResolveTenantIdAsync(Guid? requestedTenantId, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Whether the session may access a record of the given tenant: its own, or that of a tenant that has given the access
    ///     that is required when in the system tenant.  A <see cref="TenantAccessUnavailableException" /> is thrown as above.
    /// </summary>
    Task<bool> CanAccessAsync(Guid tenantId, CancellationToken cancellationToken = default);
}
