using Microsoft.Extensions.Logging;

namespace Shuttle.Access.TenantAccess;

public class TenantAccessReviewAlertService(ILogger<TenantAccessReviewAlertService> logger, ITenantAccessClient tenantAccessClient, ITenantAccessAlertService tenantAccessAlertService, TimeProvider? timeProvider = null) : ITenantAccessReviewAlertService
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task AlertAsync(CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow();
        var tenantAccessGrants = await tenantAccessClient.SearchAsync(new() { IsOutstanding = true, ShouldIncludeInactive = true, ShouldIncludeInternal = true }, cancellationToken);

        // it also remains outstanding, once it has been reviewed, until the tenant has been notified
        foreach (var tenantAccessGrant in tenantAccessGrants.Where(item => item.Internal is { ReviewedAt: null, ReviewAlertedAt: null } && item.Internal.ReviewDueAt <= now))
        {
            try
            {
                await tenantAccessAlertService.SendAsync(tenantAccessGrant, TenantAccessAlert.ReviewOverdue, cancellationToken);
                await tenantAccessClient.RecordReviewAlertAsync(tenantAccessGrant.Id, cancellationToken);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(ex, "The alert that the review of tenant access grant '{TenantAccessGrantId}' is overdue could not be sent; it will be tried again.", tenantAccessGrant.Id);
            }
        }
    }
}
