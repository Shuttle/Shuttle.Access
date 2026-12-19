using System.Collections.Immutable;
using System.Security.Claims;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.Extensions.Primitives;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using Shuttle.Access.Application;
using Shuttle.Mediator;
using static OpenIddict.Abstractions.OpenIddictConstants;
using Session = Shuttle.Access.Query.Session;

namespace Shuttle.Access.WebApi;

/// <summary>
///     The passthrough endpoints of the authorization server.  OpenIddict has already validated each request (client,
///     redirect URI, PKCE, grant type, scopes and client permissions) by the time these are reached.
/// </summary>
public static class ConnectEndpoints
{
    public const string AuthorizePath = "/connect/authorize";
    public const string EndSessionPath = "/connect/endsession";
    public const string TokenPath = "/connect/token";
    public const string UserInfoPath = "/connect/userinfo";

    public const string ConfirmField = "confirm";
    public const string ConsentAccept = "accept";
    public const string ConsentDeny = "deny";
    public const string ConsentField = "consent";

    // fields posted by the consent and sign-out pages that are not part of the OpenID Connect request
    private static readonly HashSet<string> PageFields = [ConsentField, ConfirmField, "__RequestVerificationToken"];

    private static async Task<IResult> Authorize(HttpContext httpContext, IOpenIddictApplicationManager applicationManager, IOpenIddictAuthorizationManager authorizationManager, IIdentityQuery identityQuery, ISessionQuery sessionQuery, IMediator mediator, IAntiforgery antiforgery, CancellationToken cancellationToken)
    {
        var request = httpContext.GetOpenIddictServerRequest() ?? throw new InvalidOperationException("The OpenID Connect request could not be retrieved.");

        var result = await httpContext.AuthenticateAsync(AuthorizationServerDefaults.SignInScheme);

        if (!result.Succeeded ||
            request.HasPromptValue(PromptValues.Login) ||
            (request.MaxAge.HasValue && result.Properties?.IssuedUtc != null && DateTimeOffset.UtcNow - result.Properties.IssuedUtc > TimeSpan.FromSeconds(request.MaxAge.Value)))
        {
            return request.HasPromptValue(PromptValues.None)
                ? Forbid(Errors.LoginRequired, "The user is not signed in.")
                : SignIn(httpContext);
        }

        var identityId = result.Principal.FindIdentityId();
        var sessionId = result.Principal.FindSessionId();

        var identity = identityId.HasValue
            ? (await identityQuery.SearchAsync(new Query.Identity.Specification().AddId(identityId.Value), cancellationToken)).SingleOrDefault()
            : null;

        if (identity is not { DateActivated: not null })
        {
            await httpContext.SignOutAsync(AuthorizationServerDefaults.SignInScheme);

            return Forbid(Errors.AccessDenied, "The identity may not sign in.");
        }

        // the session behind the sign-in cookie has been deleted (e.g. "log out everywhere"), so sign in again
        if (!sessionId.HasValue || !(await sessionQuery.SearchAsync(new Session.Specification().AddId(sessionId.Value), cancellationToken)).Any())
        {
            await httpContext.SignOutAsync(AuthorizationServerDefaults.SignInScheme);

            return request.HasPromptValue(PromptValues.None)
                ? Forbid(Errors.LoginRequired, "The session has ended.")
                : SignIn(httpContext);
        }

        // the identity chooses whether to continue with the current sign-in or to sign in with a different identity
        if (request.HasPromptValue(PromptValues.SelectAccount))
        {
            return SelectAccount(httpContext);
        }

        var application = await applicationManager.FindByClientIdAsync(request.ClientId!, cancellationToken) ?? throw new InvalidOperationException("The client could not be found.");
        var applicationId = await applicationManager.GetIdAsync(application, cancellationToken);
        var subject = identity.Id.ToString("D");
        var scopes = request.GetScopes();

        var authorizations = new List<object>();

        await foreach (var authorization in authorizationManager.FindAsync(subject, applicationId, Statuses.Valid, AuthorizationTypes.Permanent, scopes, cancellationToken))
        {
            authorizations.Add(authorization);
        }

        if (await applicationManager.GetConsentTypeAsync(application, cancellationToken) == ConsentTypes.Explicit &&
            (authorizations.Count == 0 || request.HasPromptValue(PromptValues.Consent)))
        {
            var consent = httpContext.Request.HasFormContentType ? httpContext.Request.Form[ConsentField].ToString() : string.Empty;

            if (string.IsNullOrEmpty(consent))
            {
                return request.HasPromptValue(PromptValues.None)
                    ? Forbid(Errors.ConsentRequired, "Interactive consent is required.")
                    : Results.Redirect($"{AuthorizationServerDefaults.ConsentPath}?returnUrl={Uri.EscapeDataString(GetRequestUrl(httpContext, AuthorizePath))}");
            }

            if (!await antiforgery.IsRequestValidAsync(httpContext))
            {
                return Forbid(Errors.InvalidRequest, "The consent could not be verified.");
            }

            if (consent != ConsentAccept)
            {
                return Forbid(Errors.AccessDenied, "The user denied the request.");
            }

            // a fresh permanent authorization records the consent that was just given
            authorizations.Clear();
        }

        // registers (or renews) the session token of this client, so that the session shows the clients it is used by
        var sessionRequest = new SessionRequest(identity.Name).WithApplication(request.ClientId!).UseDirect();

        await mediator.SendAsync(sessionRequest, cancellationToken);

        if (!sessionRequest.HasSession)
        {
            await httpContext.SignOutAsync(AuthorizationServerDefaults.SignInScheme);

            return Forbid(Errors.AccessDenied, "The identity may not hold a session.");
        }

        var claimsIdentity = CreateClaimsIdentity(identity.Id, identity.Name, sessionRequest.Session.Id);

        foreach (var claim in result.Principal.FindAll(Claims.AuthenticationMethodReference))
        {
            claimsIdentity.AddClaim(new(Claims.AuthenticationMethodReference, claim.Value));
        }

        if (result.Properties?.IssuedUtc != null)
        {
            claimsIdentity.AddClaim(new(Claims.AuthenticationTime, result.Properties.IssuedUtc.Value.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64));
        }

        SetScopes(claimsIdentity, scopes);

        var permanentAuthorization = authorizations.LastOrDefault() ??
                                     await authorizationManager.CreateAsync(claimsIdentity, subject, applicationId!, AuthorizationTypes.Permanent, claimsIdentity.GetScopes(), cancellationToken);

        claimsIdentity.SetAuthorizationId(await authorizationManager.GetIdAsync(permanentAuthorization, cancellationToken));
        claimsIdentity.SetDestinations(GetDestinations);

        return Results.SignIn(new(claimsIdentity), authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    private static ClaimsIdentity CreateClaimsIdentity(Guid identityId, string identityName, Guid sessionId)
    {
        var claimsIdentity = new ClaimsIdentity(TokenValidationParameters.DefaultAuthenticationType, Claims.Name, Claims.Role);

        claimsIdentity
            .SetClaim(Claims.Subject, identityId.ToString("D"))
            .SetClaim(Claims.Name, identityName)
            .SetClaim(Claims.PreferredUsername, identityName)
            .SetClaim(AuthorizationServerDefaults.SessionIdClaim, sessionId.ToString("D"));

        return claimsIdentity;
    }

    private static async Task<IResult> EndSession(HttpContext httpContext, ISessionTerminationService sessionTerminationService, IAntiforgery antiforgery, CancellationToken cancellationToken)
    {
        var request = httpContext.GetOpenIddictServerRequest() ?? throw new InvalidOperationException("The OpenID Connect request could not be retrieved.");

        var confirmed = httpContext.Request.HasFormContentType && httpContext.Request.Form[ConfirmField] == "true";

        // without an `id_token_hint` the request may not come from the identity's own client, so it is confirmed first
        if (string.IsNullOrWhiteSpace(request.IdTokenHint) && !confirmed)
        {
            return Results.Redirect(GetRequestUrl(httpContext, AuthorizationServerDefaults.SignOutPath));
        }

        if (confirmed && !await antiforgery.IsRequestValidAsync(httpContext))
        {
            return Results.BadRequest();
        }

        var sessionIds = new HashSet<Guid>();

        var cookie = await httpContext.AuthenticateAsync(AuthorizationServerDefaults.SignInScheme);

        if (cookie.Succeeded && cookie.Principal.FindSessionId() is { } cookieSessionId)
        {
            sessionIds.Add(cookieSessionId);
        }

        // the principal of the (validated) `id_token_hint`
        var hint = await httpContext.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

        if (hint.Principal?.FindSessionId() is { } hintSessionId)
        {
            sessionIds.Add(hintSessionId);
        }

        foreach (var sessionId in sessionIds)
        {
            await sessionTerminationService.TerminateAsync(sessionId, cancellationToken);
        }

        await httpContext.SignOutAsync(AuthorizationServerDefaults.SignInScheme);

        // OpenIddict redirects to the `post_logout_redirect_uri` when it is registered for the client
        return Results.SignOut(new() { RedirectUri = $"{AuthorizationServerDefaults.SignOutPath}?done=true" }, [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
    }

    private static IResult Forbid(string error, string description)
    {
        return Results.Forbid(new(new Dictionary<string, string?>
        {
            [OpenIddictServerAspNetCoreConstants.Properties.Error] = error,
            [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = description
        }), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
    }

    private static IEnumerable<string> GetDestinations(Claim claim)
    {
        switch (claim.Type)
        {
            case Claims.Subject:
            case AuthorizationServerDefaults.SessionIdClaim:
            {
                yield return Destinations.AccessToken;
                yield return Destinations.IdentityToken;
                yield break;
            }
            case Claims.Name:
            case Claims.PreferredUsername:
            {
                yield return Destinations.AccessToken;

                if (claim.Subject?.HasScope(Scopes.Profile) == true)
                {
                    yield return Destinations.IdentityToken;
                }

                yield break;
            }
            case Claims.AuthenticationMethodReference:
            case Claims.AuthenticationTime:
            {
                yield return Destinations.IdentityToken;
                yield break;
            }
            default:
            {
                yield return Destinations.AccessToken;
                yield break;
            }
        }
    }

    /// <summary>
    ///     The current request as a local URL (a `POST` is turned into a `GET`), without the fields of the sign-in pages
    ///     and without `prompt=login` or `prompt=select_account`, which would otherwise send the user straight back to the
    ///     sign-in page.
    /// </summary>
    private static string GetRequestUrl(HttpContext httpContext, string path)
    {
        var parameters = httpContext.Request.HasFormContentType
            ? httpContext.Request.Form.Select(item => KeyValuePair.Create(item.Key, item.Value))
            : httpContext.Request.Query.Select(item => KeyValuePair.Create(item.Key, item.Value));

        var query = new QueryBuilder();

        foreach (var (key, value) in parameters.Where(item => !PageFields.Contains(item.Key)))
        {
            if (key == Parameters.Prompt)
            {
                var prompt = string.Join(' ', value.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(item => item != PromptValues.Login && item != PromptValues.SelectAccount));

                if (!string.IsNullOrEmpty(prompt))
                {
                    query.Add(key, prompt);
                }

                continue;
            }

            foreach (var item in value)
            {
                query.Add(key, item ?? string.Empty);
            }
        }

        return $"{httpContext.Request.PathBase}{path}{query.ToQueryString()}";
    }

    public static WebApplication MapConnectEndpoints(this WebApplication app)
    {
        app.MapMethods(AuthorizePath, [HttpMethods.Get, HttpMethods.Post], Authorize)
            .DisableAntiforgery()
            .ExcludeFromDescription();

        app.MapPost(TokenPath, Token)
            .RequireRateLimiting(RateLimiting.SignInPolicyName)
            .ExcludeFromDescription();

        app.MapMethods(UserInfoPath, [HttpMethods.Get, HttpMethods.Post], UserInfo)
            .ExcludeFromDescription();

        app.MapMethods(EndSessionPath, [HttpMethods.Get, HttpMethods.Post], EndSession)
            .DisableAntiforgery()
            .ExcludeFromDescription();

        return app;
    }

    private static void SetScopes(ClaimsIdentity claimsIdentity, ImmutableArray<string> scopes)
    {
        claimsIdentity.SetScopes(scopes);

        if (scopes.Contains(AccessScopes.Access))
        {
            claimsIdentity.SetResources(AccessScopes.Resource);
        }
    }

    private static IResult SelectAccount(HttpContext httpContext)
    {
        return Results.Redirect($"{AuthorizationServerDefaults.SignInPath}?selectAccount=true&returnUrl={Uri.EscapeDataString(GetRequestUrl(httpContext, AuthorizePath))}");
    }

    private static IResult SignIn(HttpContext httpContext)
    {
        return Results.Redirect($"{AuthorizationServerDefaults.SignInPath}?returnUrl={Uri.EscapeDataString(GetRequestUrl(httpContext, AuthorizePath))}");
    }

    private static async Task<IResult> Token(HttpContext httpContext, IClientQuery clientQuery, IIdentityQuery identityQuery, ISessionQuery sessionQuery, IMediator mediator, CancellationToken cancellationToken)
    {
        var request = httpContext.GetOpenIddictServerRequest() ?? throw new InvalidOperationException("The OpenID Connect request could not be retrieved.");

        if (request.IsClientCredentialsGrantType())
        {
            return await ClientCredentialsAsync(request);
        }

        if (request.IsAuthorizationCodeGrantType() || request.IsRefreshTokenGrantType())
        {
            return await ExchangeAsync(request);
        }

        return Forbid(Errors.UnsupportedGrantType, "The grant type is not supported.");

        async Task<IResult> ClientCredentialsAsync(OpenIddictRequest openIddictRequest)
        {
            var client = string.IsNullOrWhiteSpace(openIddictRequest.ClientId)
                ? null
                : (await clientQuery.SearchAsync(new Query.Client.Specification().AddClientId(openIddictRequest.ClientId), cancellationToken)).SingleOrDefault();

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

            var claimsIdentity = CreateClaimsIdentity(identity.Id, identity.Name, sessionRequest.Session.Id);

            SetScopes(claimsIdentity, openIddictRequest.GetScopes());

            claimsIdentity.SetDestinations(_ => [Destinations.AccessToken]);

            return Results.SignIn(new(claimsIdentity), authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        }

        async Task<IResult> ExchangeAsync(OpenIddictRequest openIddictRequest)
        {
            // the principal stored in the authorization code or refresh token
            var result = await httpContext.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

            var identityId = result.Principal?.FindIdentityId();
            var sessionId = result.Principal?.FindSessionId();

            if (result.Principal == null || !identityId.HasValue || !sessionId.HasValue)
            {
                return Forbid(Errors.InvalidGrant, "The token is no longer valid.");
            }

            var identity = (await identityQuery.SearchAsync(new Query.Identity.Specification().AddId(identityId.Value), cancellationToken)).SingleOrDefault();

            if (identity is not { DateActivated: not null })
            {
                return Forbid(Errors.InvalidGrant, "The identity may no longer sign in.");
            }

            // deleting the session ends every token issued for it ("log out everywhere")
            if (!(await sessionQuery.SearchAsync(new Session.Specification().AddId(sessionId.Value), cancellationToken)).Any())
            {
                return Forbid(Errors.InvalidGrant, "The session has ended.");
            }

            var sessionRequest = new SessionRequest(identity.Name).WithApplication(openIddictRequest.ClientId!).UseDirect();

            await mediator.SendAsync(sessionRequest, cancellationToken);

            if (!sessionRequest.HasSession || sessionRequest.Session.Id != sessionId.Value)
            {
                return Forbid(Errors.InvalidGrant, "The session has ended.");
            }

            var claimsIdentity = new ClaimsIdentity(result.Principal.Claims, TokenValidationParameters.DefaultAuthenticationType, Claims.Name, Claims.Role);

            // the identity may have been renamed since the token was issued
            claimsIdentity
                .SetClaim(Claims.Name, identity.Name)
                .SetClaim(Claims.PreferredUsername, identity.Name);

            claimsIdentity.SetDestinations(GetDestinations);

            return Results.SignIn(new(claimsIdentity), authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        }
    }

    private static async Task<IResult> UserInfo(HttpContext httpContext, IIdentityQuery identityQuery, CancellationToken cancellationToken)
    {
        // the principal of the access token presented to the endpoint
        var result = await httpContext.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);

        var identityId = result.Principal?.FindIdentityId();

        var identity = identityId.HasValue
            ? (await identityQuery.SearchAsync(new Query.Identity.Specification().AddId(identityId.Value), cancellationToken)).SingleOrDefault()
            : null;

        if (result.Principal == null || identity == null)
        {
            return Results.Challenge(new(new Dictionary<string, string?>
            {
                [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidToken,
                [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = "The identity could not be found."
            }), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
        }

        var claims = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            [Claims.Subject] = identity.Id.ToString("D")
        };

        if (result.Principal.HasScope(Scopes.Profile))
        {
            claims[Claims.Name] = identity.Name;
            claims[Claims.PreferredUsername] = identity.Name;
        }

        return Results.Ok(claims);
    }
}
