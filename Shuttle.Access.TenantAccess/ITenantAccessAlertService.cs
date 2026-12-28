namespace Shuttle.Access.TenantAccess;

/// <summary>
///     Implemented by the application, which knows whom to alert and how.
/// </summary>
public interface ITenantAccessAlertService
{
    /// <summary>
    ///     Queues the alert.  A <see cref="TenantAccessAlertException" /> has to be thrown when there is nobody to alert, or when
    ///     it could not be queued, since emergency access may not go unnoticed.  The grant has no `Id` for
    ///     <see cref="TenantAccessAlert.Requested" />, since the request has not been made yet.
    /// </summary>
    Task SendAsync(WebApi.Contracts.v1.TenantAccessGrant tenantAccessGrant, TenantAccessAlert alert, CancellationToken cancellationToken = default);
}
