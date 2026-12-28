using Shuttle.Access.WebApi.Contracts.v1;

namespace Shuttle.Access.TenantAccess;

/// <summary>
///     The grants, the decisions and the access log, which are kept by Shuttle.Access.  The application acts as itself, and
///     states for whom.  Every member throws a <see cref="TenantAccessUnavailableException" /> when there is no usable answer;
///     those that change a grant throw a <see cref="TenantAccessRejectedException" /> when the change is not accepted.
/// </summary>
public interface ITenantAccessClient
{
    Task RegisterScopesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    ///     Has Shuttle.Access send its messages of the given types to the inbox.
    /// </summary>
    Task RegisterSubscriptionAsync(string inboxWorkTransportUri, IReadOnlyCollection<string> messageTypes, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Only returns the grants of the application.
    /// </summary>
    Task<IReadOnlyList<WebApi.Contracts.v1.TenantAccessGrant>> SearchAsync(WebApi.Contracts.v1.TenantAccessGrant.Specification specification, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Returns `null` when the application has no such grant, or when the tenant may not know about it and the internal
    ///     details are not included.
    /// </summary>
    Task<WebApi.Contracts.v1.TenantAccessGrant?> FindAsync(Guid id, bool shouldIncludeInternal, CancellationToken cancellationToken = default);

    Task<Guid> GrantAsync(GrantTenantAccess message, CancellationToken cancellationToken = default);
    Task<Guid> RequestAsync(RequestTenantAccess message, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Does not send an alert; see <see cref="ITenantAccessEmergencyService" />.
    /// </summary>
    Task<Guid> RequestEmergencyAsync(RequestEmergencyTenantAccess message, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Does not send an alert, so <see cref="ITenantAccessEmergencyService" /> has to be used for emergency access.
    /// </summary>
    Task ApproveAsync(Guid id, ApproveTenantAccess message, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Does not send an alert; see <see cref="ITenantAccessEmergencyService" />.
    /// </summary>
    Task ActivateAsync(Guid id, Guid identityId, CancellationToken cancellationToken = default);

    Task DeclineAsync(Guid id, Guid identityId, CancellationToken cancellationToken = default);
    Task RevokeAsync(Guid id, Guid identityId, CancellationToken cancellationToken = default);
    Task ReviewAsync(Guid id, ReviewEmergencyTenantAccess message, CancellationToken cancellationToken = default);
    Task ReleaseNotificationAsync(Guid id, Guid identityId, CancellationToken cancellationToken = default);
    Task RecordReviewAlertAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Decides on the access, and logs it.
    /// </summary>
    Task<WebApi.Contracts.v1.TenantAccessDecision> AuthorizeAsync(AuthorizeTenantAccess message, CancellationToken cancellationToken = default);

    Task AddRecordsAsync(Guid logId, IReadOnlyCollection<Guid> recordIds, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Only returns the entries of the application.
    /// </summary>
    Task<IReadOnlyList<TenantAccessLog>> SearchLogAsync(TenantAccessLog.Specification specification, CancellationToken cancellationToken = default);
}
