using Microsoft.Extensions.Options;
using Shuttle.Access.AspNetCore;

namespace Shuttle.Access.TenantAccess;

public class TenantAccessResolver(ISessionContext sessionContext, IOptions<AccessOptions> accessOptions, ITenantAccessService tenantAccessService) : ITenantAccessResolver
{
    public async Task<Guid> ResolveTenantIdAsync(Guid? requestedTenantId, CancellationToken cancellationToken = default)
    {
        if (requestedTenantId is not { } tenantId || tenantId == Guid.Empty || tenantId == sessionContext.TenantId || !sessionContext.IsSystemTenant(accessOptions.Value))
        {
            return sessionContext.TenantId;
        }

        return await tenantAccessService.IsAllowedAsync(tenantId, cancellationToken) ? tenantId : throw new TenantAccessGrantRequiredException();
    }

    public async Task<bool> CanAccessAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        if (!sessionContext.IsAuthorized || tenantId == Guid.Empty)
        {
            return false;
        }

        return sessionContext.TenantId == tenantId || (sessionContext.IsSystemTenant(accessOptions.Value) && await tenantAccessService.IsAllowedAsync(tenantId, cancellationToken));
    }
}
