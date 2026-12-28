using Microsoft.EntityFrameworkCore;
using Shuttle.Contract;

namespace Shuttle.Access.SqlServer;

public class EventSubscriptionQuery(AccessDbContext accessDbContext) : IEventSubscriptionQuery
{
    public async ValueTask<int> CountAsync(Query.EventSubscription.Specification specification, CancellationToken cancellationToken = default)
    {
        return await GetQueryable(specification).CountAsync(cancellationToken);
    }

    public async Task<IEnumerable<Query.EventSubscription>> SearchAsync(Query.EventSubscription.Specification specification, CancellationToken cancellationToken = default)
    {
        return await GetQueryable(specification)
            .OrderBy(e => e.InboxWorkTransportUri)
            .ThenBy(e => e.MessageType)
            .Select(e => new Query.EventSubscription
            {
                Id = e.Id,
                IdentityId = e.IdentityId,
                IdentityName = accessDbContext.Identities.Where(identity => identity.Id == e.IdentityId).Select(identity => identity.Name).FirstOrDefault() ?? string.Empty,
                MessageType = e.MessageType,
                InboxWorkTransportUri = e.InboxWorkTransportUri,
                RegisteredAt = e.RegisteredAt
            })
            .ToListAsync(cancellationToken);
    }

    private IQueryable<Models.EventSubscription> GetQueryable(Query.EventSubscription.Specification specification)
    {
        Guard.AgainstNull(specification);

        var queryable = accessDbContext.EventSubscriptions.AsNoTracking();

        if (specification.HasIds)
        {
            queryable = queryable.Where(e => specification.Ids.Contains(e.Id));
        }

        if (specification.HasExcludedIds)
        {
            queryable = queryable.Where(e => !specification.ExcludedIds.Contains(e.Id));
        }

        if (specification.IdentityId.HasValue)
        {
            queryable = queryable.Where(e => e.IdentityId == specification.IdentityId.Value);
        }

        if (!string.IsNullOrEmpty(specification.MessageType))
        {
            queryable = queryable.Where(e => e.MessageType == specification.MessageType);
        }

        if (specification.ShouldExcludeRemovedIdentities)
        {
            queryable = queryable.Where(e => accessDbContext.Identities.Any(identity => identity.Id == e.IdentityId));
        }

        return queryable;
    }
}
