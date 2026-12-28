namespace Shuttle.Access.TenantAccess;

/// <summary>
///     Decides on, and logs, the access of a session in the system tenant to the data of another tenant, for the current
///     request.  An endpoint uses <see cref="ITenantAccessResolver" /> instead, which also covers a session in any other tenant.
/// </summary>
public interface ITenantAccessService
{
    /// <summary>
    ///     The grant that was used last by the current request, if any.
    /// </summary>
    Guid? TenantAccessGrantId { get; }

    /// <summary>
    ///     Sets what the current request does.  Without it, access to another tenant is prohibited.
    /// </summary>
    void Begin(TenantAccessMetadata metadata, string operation, IReadOnlyCollection<string> filterNames);

    /// <summary>
    ///     For an endpoint that does something, depending on the request, that the system tenant may never do.  It has to be
    ///     called before the tenant is accessed.
    /// </summary>
    void Prohibit();

    /// <summary>
    ///     Whether the data of the tenant may be accessed.  The access is logged before this returns, once for each request and
    ///     tenant; a <see cref="TenantAccessUnavailableException" /> is thrown when that is not possible.
    /// </summary>
    Task<bool> IsAllowedAsync(Guid tenantId, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Adds the records that were returned or changed to the log.
    /// </summary>
    Task CompleteAsync(IReadOnlyCollection<TenantAccessRecord> records, CancellationToken cancellationToken = default);
}
