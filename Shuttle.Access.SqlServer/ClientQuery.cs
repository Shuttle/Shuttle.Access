using Microsoft.EntityFrameworkCore;
using Shuttle.Contract;

namespace Shuttle.Access.SqlServer;

public class ClientQuery(AccessDbContext accessDbContext) : IClientQuery
{
    public async ValueTask<int> CountAsync(Query.Client.Specification specification, CancellationToken cancellationToken = default)
    {
        return await GetQueryable(Guard.AgainstNull(specification)).CountAsync(cancellationToken);
    }

    public async Task<IEnumerable<Query.Client>> SearchAsync(Query.Client.Specification specification, CancellationToken cancellationToken = default)
    {
        var queryable = GetQueryable(Guard.AgainstNull(specification)).OrderBy(e => e.ClientId).AsQueryable();

        if (specification.MaximumRows > 0)
        {
            queryable = queryable.Take(specification.MaximumRows);
        }

        var clients = await queryable.ToListAsync(cancellationToken);

        var identityIds = clients.Where(e => e.IdentityId.HasValue).Select(e => e.IdentityId!.Value).Distinct().ToList();

        var identityNames = identityIds.Count == 0
            ? new()
            : await accessDbContext.Identities
                .AsNoTracking()
                .Where(e => identityIds.Contains(e.Id))
                .ToDictionaryAsync(e => e.Id, e => e.Name, cancellationToken);

        return clients.Select(e => new Query.Client
        {
            Id = e.Id,
            ClientId = e.ClientId,
            DisplayName = e.DisplayName,
            ClientType = (ClientType)e.ClientType,
            ApplicationType = (ClientApplicationType)e.ApplicationType,
            ConsentType = (ClientConsentType)e.ConsentType,
            IdentityId = e.IdentityId,
            IdentityName = e.IdentityId.HasValue && identityNames.TryGetValue(e.IdentityId.Value, out var identityName) ? identityName : string.Empty,
            RedirectUris = e.RedirectUris,
            PostLogoutRedirectUris = e.PostLogoutRedirectUris,
            GrantTypes = e.GrantTypes,
            Scopes = e.Scopes,
            JsonWebKeySet = e.JsonWebKeySet ?? string.Empty,
            HasSecret = e.SecretHash is { Length: > 0 },
            SecretSetAt = e.SecretSetAt,
            SecretExpiresAt = e.SecretExpiresAt,
            Status = (ClientStatus)e.Status
        });
    }

    private IQueryable<Models.Client> GetQueryable(Query.Client.Specification specification)
    {
        var queryable = accessDbContext.Clients.AsNoTracking().AsQueryable();

        if (specification.HasIds)
        {
            queryable = queryable.Where(e => specification.Ids.Contains(e.Id));
        }

        if (specification.HasExcludedIds)
        {
            queryable = queryable.Where(e => !specification.ExcludedIds.Contains(e.Id));
        }

        if (specification.ClientIds.Any())
        {
            queryable = queryable.Where(e => specification.ClientIds.Contains(e.ClientId));
        }

        if (!string.IsNullOrWhiteSpace(specification.Match))
        {
            queryable = queryable.Where(e => EF.Functions.Like(e.ClientId, $"%{specification.Match}%") || EF.Functions.Like(e.DisplayName, $"%{specification.Match}%"));
        }

        if (specification.Statuses.Any())
        {
            var statuses = specification.Statuses.Select(item => (int)item).ToList();

            queryable = queryable.Where(e => statuses.Contains(e.Status));
        }

        if (specification.IdentityId.HasValue)
        {
            queryable = queryable.Where(e => e.IdentityId == specification.IdentityId.Value);
        }

        return queryable;
    }
}
