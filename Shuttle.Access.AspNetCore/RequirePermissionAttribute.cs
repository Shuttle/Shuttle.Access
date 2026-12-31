namespace Shuttle.Access.AspNetCore;

/// <summary>
///     The MVC controller equivalent of <c>RouteHandlerBuilder.RequirePermission(string)</c>.  The session has already
///     been established by <see cref="AccessAuthenticationHandler" />, so this only applies the requirement.
/// </summary>
public class RequirePermissionAttribute(string permission) : RequireAnyPermissionAttribute(permission);
