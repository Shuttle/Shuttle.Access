using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Shuttle.Contract;

namespace Shuttle.Access.TenantAccess;

public static class RouteHandlerBuilderExtensions
{
    extension(RouteHandlerBuilder builder)
    {
        /// <summary>
        ///     Declares that the system tenant may only use the endpoint for another tenant with a grant for the scope.  The
        ///     endpoint has to call <see cref="ITenantAccessResolver" />, which applies it.
        /// </summary>
        public RouteHandlerBuilder RequireTenantAccess(string scope, TenantAccessType access)
        {
            return Guard.AgainstNull(builder).AddTenantAccess(new(Guard.AgainstEmpty(scope), access));
        }

        /// <summary>
        ///     For information that the system tenant maintains itself: no grant is required, but the access to another tenant
        ///     is logged.  Use `getTenantIdsAsync` when the endpoint does not call <see cref="ITenantAccessResolver" />.
        /// </summary>
        public RouteHandlerBuilder LogTenantAccess(TenantAccessType access, Func<EndpointFilterInvocationContext, ValueTask<IEnumerable<Guid>>>? getTenantIdsAsync = null)
        {
            return Guard.AgainstNull(builder).AddTenantAccess(new(null, access), getTenantIdsAsync);
        }

        /// <summary>
        ///     For the grants and the access log themselves: access to another tenant is neither restricted nor logged.
        /// </summary>
        public RouteHandlerBuilder ExemptFromTenantAccess()
        {
            return Guard.AgainstNull(builder).AddTenantAccess(new(null, TenantAccessType.Read, false));
        }

        private RouteHandlerBuilder AddTenantAccess(TenantAccessMetadata metadata, Func<EndpointFilterInvocationContext, ValueTask<IEnumerable<Guid>>>? getTenantIdsAsync = null)
        {
            return builder
                .WithMetadata(metadata)
                .AddEndpointFilter(new TenantAccessEndpointFilter(metadata, getTenantIdsAsync));
        }
    }
}
