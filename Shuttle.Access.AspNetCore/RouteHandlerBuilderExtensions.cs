using Microsoft.AspNetCore.Builder;
using Shuttle.Contract;

namespace Shuttle.Access.AspNetCore;

public static class RouteHandlerBuilderExtensions
{
    extension(RouteHandlerBuilder builder)
    {
        /// <summary>
        ///     Requires at least one of the permissions in the active tenant.  Requirements may be chained, in which case every
        ///     one of them has to be satisfied.
        /// </summary>
        public RouteHandlerBuilder RequireAnyPermission(params string[] permissions)
        {
            return Guard.AgainstNull(builder).WithMetadata(new AccessPermissionRequirement(permissions));
        }

        /// <summary>
        ///     Requires at least one of the permissions in the system tenant, regardless of the active tenant.  Requirements may
        ///     be chained, in which case every one of them has to be satisfied.
        /// </summary>
        public RouteHandlerBuilder RequireAnySystemPermission(params string[] permissions)
        {
            return Guard.AgainstNull(builder).WithMetadata(new AccessSystemPermissionRequirement(permissions));
        }

        public RouteHandlerBuilder RequirePermission(string permission)
        {
            return builder.RequireAnyPermission(permission);
        }

        public RouteHandlerBuilder RequireSession()
        {
            return Guard.AgainstNull(builder).WithMetadata(new AccessSessionRequirement());
        }

        public RouteHandlerBuilder RequireSystemPermission(string permission)
        {
            return builder.RequireAnySystemPermission(permission);
        }
    }
}
