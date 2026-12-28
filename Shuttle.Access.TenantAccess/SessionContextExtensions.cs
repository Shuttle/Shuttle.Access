using Shuttle.Access.AspNetCore;

namespace Shuttle.Access.TenantAccess;

// not public, since an application is likely to have the same extension
internal static class SessionContextExtensions
{
    extension(ISessionContext sessionContext)
    {
        public bool IsSystemTenant(AccessOptions accessOptions)
        {
            return sessionContext.IsAuthorized && sessionContext.TenantId.Equals(accessOptions.SystemTenantId);
        }
    }
}
