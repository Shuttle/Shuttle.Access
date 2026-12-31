using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shuttle.Access.Query;
using Shuttle.Contract;

namespace Shuttle.Access.AspNetCore;

/// <summary>
///     Applies the <see cref="AccessSessionRequirement" /> / <see cref="AccessPermissionRequirement" /> /
///     <see cref="AccessSystemPermissionRequirement" /> endpoint metadata.  Every requirement has to be
///     satisfied.  The session has already been established by <see cref="AccessAuthenticationHandler" /> and is read from the <see cref="ISessionContext" />.
/// </summary>
public class AccessAuthorizationMiddleware(ISessionContext sessionContext, IOptions<AccessOptions> accessOptions, ILogger<AccessAuthorizationMiddleware>? logger = null) : IMiddleware
{
    private readonly AccessOptions _accessOptions = Guard.AgainstNull(Guard.AgainstNull(accessOptions).Value);
    private readonly ILogger<AccessAuthorizationMiddleware> _logger = logger ?? NullLogger<AccessAuthorizationMiddleware>.Instance;
    private readonly ISessionContext _sessionContext = Guard.AgainstNull(sessionContext);

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        var endpoint = Guard.AgainstNull(context).GetEndpoint();

        var permissionRequirements = endpoint?.Metadata.GetOrderedMetadata<AccessPermissionRequirement>() ?? [];
        var sessionRequirement = endpoint?.Metadata.GetMetadata<AccessSessionRequirement>();
        var systemPermissionRequirements = endpoint?.Metadata.GetOrderedMetadata<AccessSystemPermissionRequirement>() ?? [];

        if (permissionRequirements.Count == 0 && sessionRequirement == null && systemPermissionRequirements.Count == 0)
        {
            await next(context);

            return;
        }

        if (!_sessionContext.IsAuthorized)
        {
            await context.ChallengeAsync();

            return;
        }

        if (permissionRequirements.FirstOrDefault(item => !_sessionContext.HasAnyPermission([.. item.Permissions])) is { } permissionRequirement)
        {
            LogMessage.PermissionDenied(_logger, _sessionContext.Session.IdentityName, $"{_sessionContext.TenantId:D}", string.Join(" | ", permissionRequirement.Permissions));

            await context.ForbidAsync();

            return;
        }

        if (systemPermissionRequirements.FirstOrDefault(item => !_sessionContext.Session.HasAnyPermission(_accessOptions.SystemTenantId, [.. item.Permissions])) is { } systemPermissionRequirement)
        {
            LogMessage.SystemPermissionDenied(_logger, _sessionContext.Session.IdentityName, string.Join(" | ", systemPermissionRequirement.Permissions));

            await context.ForbidAsync();

            return;
        }

        await next(context);
    }
}
