namespace Shuttle.Access.TenantAccess;

public interface ITenantAccessReviewAlertService
{
    /// <summary>
    ///     Sends an alert, once only, for each emergency access of which the review is overdue.
    /// </summary>
    Task AlertAsync(CancellationToken cancellationToken = default);
}
