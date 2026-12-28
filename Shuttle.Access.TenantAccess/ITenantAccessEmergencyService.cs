using Shuttle.Access.WebApi.Contracts.v1;

namespace Shuttle.Access.TenantAccess;

/// <summary>
///     The steps of emergency access that need an alert, on behalf of the identity of the session.  The alert is always queued
///     before Shuttle.Access is asked, so that there is never any access without one.  When the access is then not accepted there
///     was an alert for nothing, which is the safe way round.
///     A <see cref="TenantAccessRejectedException" /> is thrown when a step is not accepted, a
///     <see cref="TenantAccessAlertException" /> when the alert fails, and a <see cref="TenantAccessUnavailableException" /> when
///     Shuttle.Access is not available.
/// </summary>
public interface ITenantAccessEmergencyService
{
    Task<Guid> RequestAsync(RequestEmergencyTenantAccess message, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Starts the access that someone else has requested.
    /// </summary>
    Task ApproveAsync(Guid id, ApproveTenantAccess message, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Starts the access that the identity of the session has requested itself, without approval and for a shorter time.
    /// </summary>
    Task ActivateAsync(Guid id, CancellationToken cancellationToken = default);
}
