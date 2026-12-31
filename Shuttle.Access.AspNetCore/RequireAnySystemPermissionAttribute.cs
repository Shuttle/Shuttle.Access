using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;
using Shuttle.Access.Query;
using Shuttle.Contract;

namespace Shuttle.Access.AspNetCore;

/// <summary>
///     The MVC controller equivalent of <c>RouteHandlerBuilder.RequireAnySystemPermission(string[])</c>.  The session has
///     already been established by <see cref="AccessAuthenticationHandler" />, so this only applies the requirement.
/// </summary>
public class RequireAnySystemPermissionAttribute : TypeFilterAttribute
{
    public RequireAnySystemPermissionAttribute(params string[] permissions) : base(typeof(RequiresAnySystemPermission))
    {
        Arguments = [new AccessSystemPermissionRequirement(permissions)];
    }

    private class RequiresAnySystemPermission(ISessionContext sessionContext, IOptions<AccessOptions> accessOptions, AccessSystemPermissionRequirement requirement) : IAuthorizationFilter
    {
        public void OnAuthorization(AuthorizationFilterContext context)
        {
            Guard.AgainstNull(context);

            if (!sessionContext.IsAuthorized)
            {
                context.Result = new UnauthorizedResult();

                return;
            }

            if (!sessionContext.Session.HasAnyPermission(accessOptions.Value.SystemTenantId, [.. requirement.Permissions]))
            {
                context.Result = new ForbidResult();
            }
        }
    }
}
