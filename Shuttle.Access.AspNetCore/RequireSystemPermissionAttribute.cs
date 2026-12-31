namespace Shuttle.Access.AspNetCore;

/// <summary>
///     The MVC controller equivalent of <c>RouteHandlerBuilder.RequireSystemPermission(string)</c>.  The session has
///     already been established by <see cref="AccessAuthenticationHandler" />, so this only applies the requirement.
/// </summary>
public class RequireSystemPermissionAttribute(string permission) : RequireAnySystemPermissionAttribute(permission);
