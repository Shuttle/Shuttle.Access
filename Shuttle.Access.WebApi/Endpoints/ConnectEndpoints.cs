using System.Security.Claims;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using Shuttle.Access.Application;
using Shuttle.Mediator;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Shuttle.Access.WebApi;

/// <summary>
///     The passthrough endpoints of the authorization server.  OpenIddict has already authenticated the client and
///     validated the request (grant type, scopes and client permissions) by the time these are reached.
/// </summary>
public static class ConnectEndpoints
{
    public const string SessionIdClaim = "sid";

    private static IResult Forbid(string error, string description)
    {
        return Results.Forbid(new(new Dictionary<string, string?>
        {
            [OpenIddictServerAspNetCoreConstants.Properties.Error] = error,
            [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = description
        }), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
    }

    public static WebApplication MapConnectEndpoints(this WebApplication app)
    {
        app.MapPost("/connect/token", Token)
            .WithTags("Connect")
            .ExcludeFromDescription();

        return app;
    }

    private static async Task<IResult> Token(HttpContext httpContext, IClientQuery clientQuery, IIdentityQuery identityQuery, IMediator mediator, CancellationToken cancellationToken)
    {
        var request = httpContext.GetOpenIddictServerRequest() ?? throw new InvalidOperationException("The OpenID Connect request could not be retrieved.");

        if (!request.IsClientCredentialsGrantType())
        {
            return Forbid(Errors.UnsupportedGrantType, "The grant type is not supported.");
        }

        var client = string.IsNullOrWhiteSpace(request.ClientId)
            ? null
            : (await clientQuery.SearchAsync(new Query.Client.Specification().AddClientId(request.ClientId), cancellationToken)).SingleOrDefault();

        if (client is not { Status: ClientStatus.Active })
        {
            return Forbid(Errors.InvalidClient, "The client is not active.");
        }

        if (!client.IdentityId.HasValue)
        {
            return Forbid(Errors.UnauthorizedClient, "The client has no identity to act as.");
        }

        var identity = (await identityQuery.SearchAsync(new Query.Identity.Specification().AddId(client.IdentityId.Value), cancellationToken)).SingleOrDefault();

        if (identity == null)
        {
            return Forbid(Errors.UnauthorizedClient, "The identity of the client could not be found.");
        }

        // the same eligibility rules as any other sign-in (e.g. the identity must be activated)
        var sessionRequest = new SessionRequest(identity.Name).UseDirect();

        await mediator.SendAsync(sessionRequest, cancellationToken);

        if (!sessionRequest.HasSession)
        {
            return Forbid(Errors.AccessDenied, "The identity of the client may not hold a session.");
        }

        var claimsIdentity = new ClaimsIdentity(TokenValidationParameters.DefaultAuthenticationType, Claims.Name, Claims.Role);

        claimsIdentity
            .SetClaim(Claims.Subject, identity.Id.ToString("D"))
            .SetClaim(Claims.Name, identity.Name)
            .SetClaim(SessionIdClaim, sessionRequest.Session.Id.ToString("D"));

        var scopes = request.GetScopes();

        claimsIdentity.SetScopes(scopes);

        if (scopes.Contains(AccessScopes.Access))
        {
            claimsIdentity.SetResources(AccessScopes.Resource);
        }

        claimsIdentity.SetDestinations(_ => [Destinations.AccessToken]);

        return Results.SignIn(new(claimsIdentity), authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }
}
