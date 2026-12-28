using Microsoft.EntityFrameworkCore;
using Shuttle.Contract;

namespace Shuttle.Access.SqlServer;

public class TenantAccessLogQuery(AccessDbContext accessDbContext) : ITenantAccessLogQuery
{
    public async ValueTask<int> CountAsync(Query.TenantAccessLog.Specification specification, CancellationToken cancellationToken = default)
    {
        return await GetQueryable(specification).CountAsync(cancellationToken);
    }

    public async Task<IEnumerable<Query.TenantAccessLog>> SearchAsync(Query.TenantAccessLog.Specification specification, CancellationToken cancellationToken = default)
    {
        return await GetQueryable(specification)
            .OrderByDescending(e => e.AccessedAt)
            .ThenBy(e => e.Id)
            .Skip((int)Math.Min((specification.PageNumber - 1L) * specification.PageSize, int.MaxValue))
            .Take(specification.PageSize)
            .Select(e => new Query.TenantAccessLog
            {
                Id = e.Id,
                AccessedAt = e.AccessedAt,
                TenantId = e.TenantId,
                TenantName = accessDbContext.Tenants.Where(tenant => tenant.Id == e.TenantId).Select(tenant => tenant.Name).FirstOrDefault() ?? string.Empty,
                Application = e.Application,
                TenantAccessGrantId = e.TenantAccessGrantId,
                TicketReference = e.TicketReference,
                IdentityId = e.IdentityId,
                IdentityName = e.IdentityName,
                Operation = e.Operation,
                Scope = e.Scope,
                IsWrite = e.IsWrite,
                Outcome = (TenantAccessOutcome)e.Outcome,
                FilterNames = e.FilterNames,
                RecordIds = e.RecordIds,
                RecordCount = e.RecordCount
            })
            .ToListAsync(cancellationToken);
    }

    private IQueryable<Models.TenantAccessLog> GetQueryable(Query.TenantAccessLog.Specification specification)
    {
        Guard.AgainstNull(specification);

        var queryable = accessDbContext.TenantAccessLogs.AsNoTracking();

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

        if (specification.TenantAccessGrantId.HasValue)
        {
            queryable = queryable.Where(e => e.TenantAccessGrantId == specification.TenantAccessGrantId.Value);
        }

        if (specification.IdentityId.HasValue)
        {
            queryable = queryable.Where(e => e.IdentityId == specification.IdentityId.Value);
        }

        if (specification.Outcome.HasValue)
        {
            var outcome = (int)specification.Outcome.Value;

            queryable = queryable.Where(e => e.Outcome == outcome);
        }

        if (specification.AccessedAtFromInclusive.HasValue)
        {
            queryable = queryable.Where(e => e.AccessedAt >= specification.AccessedAtFromInclusive.Value);
        }

        if (specification.AccessedAtToExclusive.HasValue)
        {
            queryable = queryable.Where(e => e.AccessedAt < specification.AccessedAtToExclusive.Value);
        }

        if (!specification.ShouldIncludeInternal)
        {
            queryable = queryable.Where(e => !accessDbContext.TenantAccessGrants.Any(grant => grant.Id == e.TenantAccessGrantId && grant.LegalBasis != null && grant.NotificationReleasedAt == null));
        }

        return queryable;
    }
}
