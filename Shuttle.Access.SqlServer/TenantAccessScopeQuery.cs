using Microsoft.EntityFrameworkCore;
using Shuttle.Contract;

namespace Shuttle.Access.SqlServer;

public class TenantAccessScopeQuery(AccessDbContext accessDbContext) : ITenantAccessScopeQuery
{
    public async ValueTask<int> CountAsync(Query.TenantAccessScope.Specification specification, CancellationToken cancellationToken = default)
    {
        return await GetQueryable(specification).CountAsync(cancellationToken);
    }

    public async Task<IEnumerable<Query.TenantAccessScope>> SearchAsync(Query.TenantAccessScope.Specification specification, CancellationToken cancellationToken = default)
    {
        return await GetQueryable(specification)
            .OrderBy(e => e.Name)
            .Select(e => new Query.TenantAccessScope
            {
                Name = e.Name,
                Application = e.Application,
                Description = e.Description,
                IsWriteAvailable = e.IsWriteAvailable
            })
            .ToListAsync(cancellationToken);
    }

    private IQueryable<Models.TenantAccessScope> GetQueryable(Query.TenantAccessScope.Specification specification)
    {
        Guard.AgainstNull(specification);

        var queryable = accessDbContext.TenantAccessScopes.AsNoTracking();

        if (specification.Names.Any())
        {
            queryable = queryable.Where(e => specification.Names.Contains(e.Name));
        }

        if (!string.IsNullOrEmpty(specification.Application))
        {
            queryable = queryable.Where(e => e.Application == specification.Application);
        }

        if (specification.IdentityId.HasValue)
        {
            queryable = queryable.Where(e => e.IdentityId == specification.IdentityId.Value);
        }

        return queryable;
    }
}
