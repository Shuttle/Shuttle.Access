using Microsoft.EntityFrameworkCore;
using Shuttle.Contract;

namespace Shuttle.Access.SqlServer;

public class TenantAccessGrantQuery(AccessDbContext accessDbContext, TimeProvider? timeProvider = null) : ITenantAccessGrantQuery
{
    private const int Emergency = (int)TenantAccessGrantType.Emergency;

    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async ValueTask<int> CountAsync(Query.TenantAccessGrant.Specification specification, CancellationToken cancellationToken = default)
    {
        return await GetQueryable(specification, _timeProvider.GetUtcNow()).CountAsync(cancellationToken);
    }

    public async Task<IEnumerable<Query.TenantAccessGrant>> SearchAsync(Query.TenantAccessGrant.Specification specification, CancellationToken cancellationToken = default)
    {
        var now = _timeProvider.GetUtcNow();

        var queryable = GetQueryable(specification, now)
            .OrderByDescending(e => e.RequestedAt ?? e.GrantedAt)
            .ThenBy(e => e.Id)
            .AsQueryable();

        if (specification.MaximumRows > 0)
        {
            queryable = queryable.Take(specification.MaximumRows);
        }

        return (await queryable
                .Select(e => new
                {
                    Model = e,
                    TenantName = accessDbContext.Tenants.Where(tenant => tenant.Id == e.TenantId).Select(tenant => tenant.Name).FirstOrDefault()
                })
                .ToListAsync(cancellationToken))
            .Select(item => Map(item.Model, item.TenantName ?? string.Empty, now, specification.ShouldIncludeInternal));
    }

    private IQueryable<Models.TenantAccessGrant> GetQueryable(Query.TenantAccessGrant.Specification specification, DateTimeOffset now)
    {
        Guard.AgainstNull(specification);

        var queryable = accessDbContext.TenantAccessGrants.AsNoTracking();

        if (specification.HasIds)
        {
            queryable = queryable.Where(e => specification.Ids.Contains(e.Id));
        }

        if (specification.HasExcludedIds)
        {
            queryable = queryable.Where(e => !specification.ExcludedIds.Contains(e.Id));
        }

        if (specification.TenantId.HasValue)
        {
            queryable = queryable.Where(e => e.TenantId == specification.TenantId.Value);
        }

        if (!string.IsNullOrEmpty(specification.Application))
        {
            queryable = queryable.Where(e => e.Application == specification.Application);
        }

        if (specification.ApplicationIdentityId.HasValue)
        {
            queryable = queryable.Where(e => accessDbContext.TenantAccessScopes.Any(scope => scope.Application == e.Application && scope.IdentityId == specification.ApplicationIdentityId.Value));
        }

        // the same rule as `TenantAccessGrant.IsVisibleToTenant`
        if (!specification.ShouldIncludeInternal)
        {
            queryable = queryable.Where(e => e.Type != Emergency || (e.GrantedAt != null && (e.LegalBasis == null || e.NotificationReleasedAt != null)));
        }

        // the same rules as `TenantAccessGrant.GetStatus`
        if (specification.IsOutstanding)
        {
            queryable = queryable.Where(e => e.Type == Emergency && e.GrantedAt != null && (e.RevokedAt != null || e.ExpiresAt <= now) && (e.ReviewedAt == null || (e.LegalBasis != null && e.NotificationReleasedAt == null)));
        }
        else if (!specification.ShouldIncludeInactive)
        {
            queryable = queryable.Where(e => e.RevokedAt == null && e.DeclinedAt == null && (e.ExpiresAt == null ? e.LapsesAt > now : e.ExpiresAt > now));
        }

        return queryable;
    }

    private static Query.TenantAccessGrant Map(Models.TenantAccessGrant model, string tenantName, DateTimeOffset now, bool shouldIncludeInternal)
    {
        return new()
        {
            Id = model.Id,
            TenantId = model.TenantId,
            TenantName = tenantName,
            Type = (TenantAccessGrantType)model.Type,
            Status = TenantAccessGrant.GetStatus(now, model.LapsesAt, model.ExpiresAt, model.DeclinedAt, model.RevokedAt),
            Application = model.Application,
            TicketReference = model.TicketReference,
            Reason = model.Reason,
            Scopes = model.Scopes,
            IsWriteAllowed = model.IsWriteAllowed,
            DurationHours = model.DurationHours,
            RequestedAt = model.RequestedAt,
            RequestedBy = model.RequestedBy,
            LapsesAt = model.LapsesAt,
            GrantedAt = model.GrantedAt,
            GrantedBy = model.GrantedBy,
            ExpiresAt = model.ExpiresAt,
            DeclinedAt = model.DeclinedAt,
            DeclinedBy = model.DeclinedBy,
            RevokedAt = model.RevokedAt,
            RevokedBy = model.RevokedBy,
            Category = (EmergencyAccessCategory?)model.Category,
            IsUnapproved = model.IsUnapproved,
            Internal = shouldIncludeInternal
                ? new()
                {
                    IsNotificationWithheld = model.LegalBasis != null && !model.NotificationReleasedAt.HasValue,
                    LegalBasis = model.LegalBasis,
                    LegalBasisConfirmedBy = model.LegalBasisConfirmedBy,
                    NotificationReleasedAt = model.NotificationReleasedAt,
                    NotificationReleasedBy = model.NotificationReleasedBy,
                    ReviewDueAt = model.ReviewDueAt,
                    ReviewAlertedAt = model.ReviewAlertedAt,
                    ReviewedAt = model.ReviewedAt,
                    ReviewedBy = model.ReviewedBy,
                    ReviewOutcome = (EmergencyAccessReviewOutcome?)model.ReviewOutcome,
                    ReviewNotes = model.ReviewNotes
                }
                : null
        };
    }
}
