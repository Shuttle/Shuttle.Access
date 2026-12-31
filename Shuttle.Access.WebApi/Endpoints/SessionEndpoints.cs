using System.Transactions;
using Asp.Versioning;
using Asp.Versioning.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Shuttle.Access.Application;
using Shuttle.Access.AspNetCore;
using Shuttle.Access.Messages.v1;
using Shuttle.Access.Query;
using Shuttle.Contract;
using Shuttle.Hopper;
using Shuttle.Mediator;
using Session = Shuttle.Access.Query.Session;

namespace Shuttle.Access.WebApi;

public static class SessionEndpoints
{
    private static async Task<IResult> Delete(ISessionTerminationService sessionTerminationService, Guid sessionId, CancellationToken cancellationToken)
    {
        await sessionTerminationService.TerminateAsync(sessionId, cancellationToken);

        return Results.Ok();
    }

    private static async Task<IResult> DeleteAll(ISessionContext sessionContext, IBus bus, ISessionQuery sessionQuery, ISessionCache sessionCache, CancellationToken cancellationToken)
    {
        if (!sessionContext.IsAuthorized)
        {
            return Results.Unauthorized();
        }

        using (var tx = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
        {
            await sessionQuery.RemoveAsync(new(), cancellationToken);

            sessionCache.Flush();

            await bus.PublishAsync(new AllSessionsDeleted(), cancellationToken);

            tx.Complete();
        }

        return Results.Ok();
    }

    private static async Task<IResult> DeleteSelf(ISessionTerminationService sessionTerminationService, HttpContext httpContext, CancellationToken cancellationToken)
    {
        var sessionId = httpContext.FindSessionId();
        var tenantId = httpContext.FindTenantId();

        if (tenantId == null || sessionId == null)
        {
            return Results.BadRequest();
        }

        await sessionTerminationService.TerminateAsync(sessionId.Value, cancellationToken);

        return Results.Ok();
    }

    private static async Task<IResult> GetSelf(IOptions<AccessOptions> accessOptions, IHashingService hashingService, ISessionContext sessionContext, ISessionCache sessionCache, ISessionQuery sessionQuery, IMediator mediator, HttpContext httpContext, CancellationToken cancellationToken)
    {
        var identityName = httpContext.FindIdentityName();
        var token = httpContext.FindToken();

        if (string.IsNullOrWhiteSpace(identityName))
        {
            return Results.BadRequest();
        }

        var specification = new Session.Specification().WithIdentityName(identityName);
        var session = sessionCache.Find(specification);

        if (session == null)
        {
            session = await sessionQuery.FindAsync(specification, cancellationToken);

            if (session != null)
            {
                sessionCache.Add(session);
            }
        }

        if (session != null)
        {
            if (token.HasValue)
            {
                var tokenHash = Convert.ToHexString(hashingService.Sha256(token.Value.ToString("D")));
                var sessionToken = session.Tokens.FirstOrDefault(item => item.TokenHash.Equals(tokenHash, StringComparison.InvariantCultureIgnoreCase));

                if (sessionToken != null && !session.HasExpired(accessOptions.Value.SessionRenewalTolerance, sessionToken.Application))
                {
                    return Results.Ok(session.Map());
                }
            }

            if (!session.HasExpired(accessOptions.Value.SessionRenewalTolerance, "Access"))
            {
                return Results.Ok(session.Map());
            }
        }

        var sessionRequest = new SessionRequest(identityName);

        if (token.HasValue)
        {
            sessionRequest.UseSessionToken(token.Value);
        }
        else
        {
            sessionRequest.UseDirect();
        }

        await mediator.SendAsync(sessionRequest, cancellationToken);

        if (sessionRequest.Result == SessionRequestResult.Forbidden)
        {
            return Results.Forbid();
        }

        if (!sessionRequest.HasSession)
        {
            return Results.NotFound();
        }

        sessionCache.Add(sessionRequest.Session);

        return Results.Ok(sessionRequest.Session.Map());
    }

    /// <summary>
    ///     The active tenants of the caller's identity, for callers that did not register their session through
    ///     `POST /v1/sessions` (which returns them), e.g. those signed in through the authorization server.
    /// </summary>
    private static async Task<IResult> GetSelfTenants(IIdentityQuery identityQuery, HttpContext httpContext, CancellationToken cancellationToken)
    {
        var sessionId = httpContext.FindSessionId();
        var identityName = httpContext.FindIdentityName();

        if (sessionId == null || string.IsNullOrWhiteSpace(identityName))
        {
            return Results.Unauthorized();
        }

        var identity = (await identityQuery.SearchAsync(new Query.Identity.Specification().WithName(identityName).IncludeTenants(), cancellationToken)).SingleOrDefault();

        return Results.Ok((identity?.Tenants ?? [])
            .Where(item => item.Status == TenantStatus.Active)
            .Select(item => new Contracts.v1.Tenant
            {
                Id = item.Id,
                Name = item.Name,
                Status = (int)item.Status,
                StatusName = item.Status.ToString()
            })
            .ToList());
    }

    private static Session.Specification GetSpecification(Contracts.v1.Session.Specification model, IHashingService hashingService)
    {
        var specification = new Session.Specification()
            .AddIds(model.Ids);

        if (model.Token != null)
        {
            specification.WithTokenHash(hashingService.Sha256(model.Token.Value.ToString("D")));
        }

        if (!string.IsNullOrWhiteSpace(model.TokenHash))
        {
            specification.WithTokenHash(model.TokenHash);
        }

        if (model.IdentityId.HasValue)
        {
            specification.WithIdentityId(model.IdentityId.Value);
        }

        if (!string.IsNullOrWhiteSpace(model.IdentityName))
        {
            specification.WithIdentityName(model.IdentityName);
        }

        if (!string.IsNullOrWhiteSpace(model.IdentityNameMatch))
        {
            specification.WithIdentityNameMatch(model.IdentityNameMatch);
        }

        if (!string.IsNullOrWhiteSpace(model.Application))
        {
            specification.WithApplication(model.Application);
        }

        return specification;
    }

    public static WebApplication MapSessionEndpoints(this WebApplication app, ApiVersionSet versionSet)
    {
        var apiVersion1 = new ApiVersion(1, 0);

        app.MapPost("/v{version:apiVersion}/sessions/search", PostSearch)
            .WithTags("Sessions")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequirePermission(AccessPermissions.Sessions.View)
            .Produces<List<Contracts.v1.Session>>();

        app.MapPost("/v{version:apiVersion}/sessions", Post)
            .RequireRateLimiting(RateLimiting.SignInPolicyName)
            .WithTags("Sessions")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1);

        app.MapDelete("/v{version:apiVersion}/sessions/self", DeleteSelf)
            .WithTags("Sessions")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1);

        app.MapGet("/v{version:apiVersion}/sessions/self", GetSelf)
            .WithTags("Sessions")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1);

        app.MapGet("/v{version:apiVersion}/sessions/self/tenants", GetSelfTenants)
            .WithTags("Sessions")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1);

        app.MapDelete("/v{version:apiVersion}/sessions", DeleteAll)
            .WithTags("Sessions")
            .RequireSystemPermission(AccessPermissions.Sessions.Manage)
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1);

        app.MapDelete("/v{version:apiVersion}/sessions/{sessionId:Guid}", Delete)
            .WithTags("Sessions")
            .RequireSystemPermission(AccessPermissions.Sessions.Manage)
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1);

        return app;
    }

    private static async Task<IResult> Post(ILogger<SessionRequest> logger, IOptions<AccessOptions> accessOptions, IOptions<ApiOptions> apiOptions, IBus bus, ISessionContext sessionContext, IMediator mediator, HttpContext httpContext, [FromBody] Contracts.v1.SessionRequest message, CancellationToken cancellationToken)
    {
        var options = Guard.AgainstNull(apiOptions.Value);

        if (!options.AllowPasswordAuthentication && !string.IsNullOrWhiteSpace(message.Password))
        {
            return Results.BadRequest(Resources.PasswordAuthenticationNotAllowed);
        }

        if (string.IsNullOrWhiteSpace(message.IdentityName))
        {
            return Results.BadRequest(Resources.SessionIdentityNameRequired);
        }

        var sessionRequest = new SessionRequest(message.IdentityName);

        if (!string.IsNullOrWhiteSpace(message.Application))
        {
            sessionRequest.WithApplication(message.Application);
        }

        if (!string.IsNullOrWhiteSpace(message.Password))
        {
            sessionRequest.UsePassword(message.Password).WithOneTimeCode(message.OneTimeCode);
        }
        else if (!Guid.Empty.Equals(message.Token))
        {
            sessionRequest.UseSessionToken(message.Token);
        }
        else
        {
            var tenantId = httpContext.FindTenantId();
            var identityName = httpContext.FindIdentityName();

            if (string.IsNullOrWhiteSpace(identityName) || !identityName.Equals(message.IdentityName, StringComparison.InvariantCultureIgnoreCase))
            {
                if (!sessionContext.IsAuthorized)
                {
                    if (tenantId == null || string.IsNullOrWhiteSpace(identityName))
                    {
                        return Results.BadRequest(Resources.HttpContextIdentityNotFound);
                    }

                    LogMessage.RegisterSessionIdentityMismatch(logger, identityName, message.IdentityName);

                    return Results.BadRequest($"The identity determined from the HTTP Context is '{identityName}' but the session registration request is for '{message.IdentityName}'.");
                }

                if (!sessionContext.Session.HasPermission(accessOptions.Value.SystemTenantId, AccessPermissions.Sessions.Register))
                {
                    LogMessage.RegisterSessionUnauthorized(logger, sessionContext.Session.IdentityName);

                    return Results.Unauthorized();
                }
            }

            sessionRequest.UseDirect();
        }

        await mediator.SendAsync(sessionRequest, cancellationToken);

        return Results.Ok(sessionRequest.GetSessionResponse(false));
    }

    private static async Task<IResult> PostSearch(ISessionContext sessionContext, IOptions<AccessOptions> accessOptions, ISessionQuery sessionQuery, IHashingService hashingService, [FromBody] Contracts.v1.Session.Specification model, CancellationToken cancellationToken)
    {
        if (!sessionContext.IsAuthorized)
        {
            return Results.Unauthorized();
        }

        var specification = GetSpecification(model, hashingService);

        if (sessionContext.TenantId.Equals(accessOptions.Value.SystemTenantId))
        {
            return Results.Ok((await sessionQuery.SearchAsync(specification, cancellationToken)).Select(session => session.Map()).ToList());
        }

        // An identity has a single session across all of its tenants, so a caller operating in any tenant other than the
        // system tenant only sees the sessions of the identities in that tenant, with the permissions that apply to it.
        var sessions = (await sessionQuery.SearchAsync(specification.WithTenantId(sessionContext.TenantId), cancellationToken)).ToList();

        foreach (var session in sessions)
        {
            session.Permissions = session.Permissions.Where(item => item.TenantId.Equals(sessionContext.TenantId)).ToList();
        }

        return Results.Ok(sessions.Select(session => session.Map()).ToList());
    }
}