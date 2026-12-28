namespace Shuttle.Access.Application;

internal static class TenantAccessQueryExtensions
{
    extension(IIdentityQuery identityQuery)
    {
        public async Task<TenantAccessPerson> GetTenantAccessPersonAsync(Guid identityId, CancellationToken cancellationToken = default)
        {
            var identity = identityId == Guid.Empty
                ? null
                : (await identityQuery.SearchAsync(new Query.Identity.Specification().AddId(identityId).IncludeTenants().IncludeRoles(), cancellationToken)).SingleOrDefault();

            // a role in a tenant gives as much access as belonging to it does
            return identity != null
                ? new(new(identity.Id, identity.Name), identity.Tenants.Select(item => item.Id).Union(identity.Roles.Select(item => item.TenantId)).ToHashSet())
                : throw new TenantAccessRefusedException("The identity on whose behalf the application is acting is not known.");
        }
    }

    extension(ITenantAccessScopeQuery tenantAccessScopeQuery)
    {
        /// <summary>
        ///     Whether the scopes of the application were registered by the given identity.
        /// </summary>
        public async ValueTask<bool> OwnsApplicationAsync(Guid applicationIdentityId, string application, CancellationToken cancellationToken = default)
        {
            return !string.IsNullOrWhiteSpace(application) && await tenantAccessScopeQuery.CountAsync(new Query.TenantAccessScope.Specification().WithApplication(application).WithIdentityId(applicationIdentityId), cancellationToken) > 0;
        }
    }
}
