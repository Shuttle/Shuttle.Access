using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Shuttle.Contract;

namespace Shuttle.Access.AspNetCore;

/// <summary>
///     The MVC controller equivalent of <c>RouteHandlerBuilder.RequireAnyPermission(string[])</c>.  The session has already
///     been established by <see cref="AccessAuthenticationHandler" />, so this only applies the requirement.
/// </summary>
public class RequireAnyPermissionAttribute : TypeFilterAttribute
{
    public RequireAnyPermissionAttribute(params string[] permissions) : base(typeof(RequiresAnyPermission))
    {
        Arguments = [new AccessPermissionRequirement(permissions)];
    }

    private class RequiresAnyPermission(ISessionContext sessionContext, AccessPermissionRequirement requirement) : IAuthorizationFilter
    {
        public void OnAuthorization(AuthorizationFilterContext context)
        {
            Guard.AgainstNull(context);

            if (!sessionContext.IsAuthorized)
            {
                context.Result = new UnauthorizedResult();

                return;
            }

            if (!sessionContext.HasAnyPermission([.. requirement.Permissions]))
            {
                context.Result = new ForbidResult();
            }
        }
    }
}
