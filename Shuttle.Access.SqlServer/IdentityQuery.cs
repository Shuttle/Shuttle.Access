using Microsoft.EntityFrameworkCore;
using Shuttle.Access.Query;
using Shuttle.Contract;

namespace Shuttle.Access.SqlServer;

public class IdentityQuery(AccessDbContext accessDbContext) : IIdentityQuery
{
    private readonly AccessDbContext _accessDbContext = Guard.AgainstNull(accessDbContext);

    public async ValueTask<int> AdministratorCountAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        return await _accessDbContext.IdentityRoles.CountAsync(item => item.TenantId == tenantId && item.Role.Name == "Access Administrator", cancellationToken);
    }

    public async ValueTask<int> CountAsync(Query.Identity.Specification specification, CancellationToken cancellationToken = default)
    {
        return await GetQueryable(specification).CountAsync(cancellationToken);
    }

    public async ValueTask<Guid> IdAsync(string identityName, CancellationToken cancellationToken = default)
    {
        return (await _accessDbContext.Identities.FirstOrDefaultAsync(item => item.Name == identityName || item.IdentityAlternateNames.Any(alternateName => alternateName.Name == identityName), cancellationToken)).GuardAgainstRecordNotFound(identityName).Id;
    }

    public async Task<IEnumerable<Session.SessionPermission>> PermissionsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return await _accessDbContext.Identities.AsNoTracking()
            .Where(identity => identity.Id == id)
            .SelectMany(identity => identity.IdentityRoles
                .SelectMany(identityRole => identityRole.Role.RolePermissions
                    .Select(rolePermission => new { rolePermission.Permission.Id, rolePermission.Permission.Name, rolePermission.TenantId, })))
            .Select(permission => new Session.SessionPermission
            {
                Id = permission.Id,
                TenantId = permission.TenantId,
                Name = permission.Name
            })
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
    }

    public async Task<IEnumerable<Guid>> RoleIdsAsync(Query.Identity.Specification specification, CancellationToken cancellationToken = default)
    {
        return (await SearchAsync(specification.IncludeRoles(), cancellationToken))
            .SelectMany(e => e.Roles.Select(item => item.Id)).ToList();
    }

    public async Task<IEnumerable<Guid>> TenantIdsAsync(Query.Identity.Specification specification, CancellationToken cancellationToken = default)
    {
        return (await SearchAsync(specification.IncludeTenants(), cancellationToken))
            .SelectMany(e => e.Tenants.Select(item => item.Id)).ToList();
    }

    public async Task<IEnumerable<Query.Identity>> SearchAsync(Query.Identity.Specification specification, CancellationToken cancellationToken = default)
    {
        return (await GetSearchQueryable(specification)
                .ToListAsync(cancellationToken))
            .Select(e => new Query.Identity
            {
                Id = e.Id,
                Name = e.Name,
                Description = e.Description,
                DateRegistered = e.DateRegistered,
                DateActivated = e.DateActivated,
                AuthenticatorRegisteredAt = e.AuthenticatorRegisteredAt,
                RegisteredBy = e.RegisteredBy,
                SignInMethods = (IdentitySignInMethods)e.SignInMethods,
                ExternalLogins = e.IdentityExternalLogins.Select(item => new Query.Identity.ExternalLogin
                {
                    Method = (IdentitySignInMethods)item.Method,
                    Provider = item.Provider,
                    Subject = item.Subject,
                    LinkedAt = item.LinkedAt
                }).OrderBy(item => item.Provider).ToList(),
                AlternateNames = e.IdentityAlternateNames.Select(item => item.Name).ToList(),
                Tenants = e.IdentityTenants.Select(item => new Query.Tenant
                {
                    Id = item.TenantId,
                    Name = item.Tenant.Name,
                    Status = (TenantStatus)item.Tenant.Status
                }).ToList(),
                Roles = e.IdentityRoles.Select(item => new Query.Role
                {
                    Id = item.RoleId,
                    Name = item.Role.Name,
                    TenantId = item.Role.TenantId,
                    TenantName = item.Role.Tenant.Name,
                    Permissions = specification.ShouldIncludePermissions
                        ? item.Role.RolePermissions.Select(rp => new Query.Permission
                        {
                            Id = rp.Permission.Id,
                            Name = rp.Permission.Name,
                            Status = (PermissionStatus)rp.Permission.Status,
                            Description = rp.Permission.Description
                        }).ToList()
                        : []
                }).ToList()
            });
    }

    private IQueryable<Models.Identity> GetQueryable(Query.Identity.Specification specification)
    {
        var queryable = _accessDbContext.Identities
            .AsNoTracking();

        queryable = specification.ShouldIncludeAlternateNames
            ? queryable.Include(item => item.IdentityAlternateNames)
            : queryable;

        queryable = specification.ShouldIncludeExternalLogins
            ? queryable.Include(item => item.IdentityExternalLogins)
            : queryable;

        queryable = specification.ShouldIncludeTenants
            ? queryable.Include(item => item.IdentityTenants).ThenInclude(item => item.Tenant)
            : queryable;

        queryable = specification.ShouldIncludeRoles
            ? queryable.Include(item => item.IdentityRoles.Where(role => specification.TenantId == null || role.TenantId == specification.TenantId))
                .ThenInclude(item => item.Role)
                .ThenInclude(item => item.Tenant)
            : queryable;

        queryable = specification.ShouldIncludePermissions
            ? queryable.Include(item => item.IdentityRoles).ThenInclude(item => item.Role).ThenInclude(item => item.RolePermissions).ThenInclude(item => item.Permission)
            : queryable;

        if (!string.IsNullOrEmpty(specification.NameMatch))
        {
            queryable = queryable.Where(e => e.Name.Contains(specification.NameMatch) || e.IdentityAlternateNames.Any(alternateName => alternateName.Name.Contains(specification.NameMatch)));
        }

        if (!string.IsNullOrEmpty(specification.Name))
        {
            queryable = queryable.Where(e => e.Name == specification.Name || e.IdentityAlternateNames.Any(alternateName => alternateName.Name == specification.Name));
        }

        if (specification.SignInMethod is { } signInMethod)
        {
            var flags = (int)signInMethod;

            queryable = queryable.Where(e => (e.SignInMethods & flags) == flags);
        }

        if (specification.TenantId != null)
        {
            queryable = queryable.Where(e => e.IdentityTenants.Any(it => it.TenantId == specification.TenantId));
        }

        if (!string.IsNullOrEmpty(specification.RoleName))
        {
            queryable = queryable.Where(e => e.IdentityRoles.Any(ir => ir.Role.Name == specification.RoleName));
        }

        if (specification.RoleId != null)
        {
            queryable = queryable.Where(e => e.IdentityRoles.Any(ir => ir.RoleId == specification.RoleId));
        }

        if (specification.PermissionId != null)
        {
            queryable = queryable.Where(e => e.IdentityRoles.Any(ir => ir.Role.RolePermissions.Any(rp => rp.PermissionId == specification.PermissionId)));
        }

        if (specification.HasIds)
        {
            queryable = queryable.Where(e => specification.Ids.Contains(e.Id));
        }

        if (specification.HasExcludedIds)
        {
            queryable = queryable.Where(e => !specification.ExcludedIds.Contains(e.Id));
        }

        return queryable;
    }

    private IQueryable<Models.Identity> GetSearchQueryable(Query.Identity.Specification specification)
    {
        // ordering by a unique key before `Take` keeps the split include queries consistent with the limited rows
        var queryable = GetQueryable(specification)
            .OrderBy(e => e.Name)
            .ThenBy(e => e.Id)
            .AsQueryable();

        if (specification.MaximumRows > 0)
        {
            queryable = queryable.Take(specification.MaximumRows);
        }

        return queryable;
    }
}