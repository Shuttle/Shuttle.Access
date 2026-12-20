using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shuttle.Access.Application;
using Shuttle.Access.AspNetCore;
using Shuttle.Access.Query;
using Shuttle.Contract;
using Shuttle.Mediator;
using OpenIddict.Validation.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Shuttle.Access.WebApi;

/// <summary>
///     Resolves the session directly from the credential presented by the caller — an access token issued by this
///     web API's own authorization server, a JSON Web Token validated against the configured <see cref="IssuerOptions" />,
///     or a Shuttle.Access session token.
/// </summary>
/// <remarks>
///     This is the authority, and the only place in the platform where issuers and tokens are validated.  Applications
///     that call this web API use the default `DelegatedSessionResolver` instead, which asks this web API who the
///     caller is, so that security configuration is not duplicated across deployments.
/// </remarks>
public class AccessSessionResolver(IOptions<AccessOptions> accessOptions, IOptions<AuthorizationServerOptions> authorizationServerOptions, ISessionCache sessionCache, ISessionQuery sessionQuery, IJwtService jwtService, IMediator mediator, ILogger<AccessSessionResolver>? logger = null) : ISessionResolver
{
    public const string BearerScheme = "Bearer ";
    public const string SessionTokenScheme = "Shuttle.Access ";

    public static readonly Regex TokenExpression = new(@"token\s*=\s*(?<token>[0-9a-fA-F-]{36})", RegexOptions.IgnoreCase);

    private readonly AccessOptions _accessOptions = Guard.AgainstNull(Guard.AgainstNull(accessOptions).Value);
    private readonly AuthorizationServerOptions _authorizationServerOptions = Guard.AgainstNull(Guard.AgainstNull(authorizationServerOptions).Value);
    private readonly IJwtService _jwtService = Guard.AgainstNull(jwtService);
    private readonly IMediator _mediator = Guard.AgainstNull(mediator);
    private readonly ILogger<AccessSessionResolver> _logger = logger ?? NullLogger<AccessSessionResolver>.Instance;
    private readonly ISessionCache _sessionCache = Guard.AgainstNull(sessionCache);
    private readonly ISessionQuery _sessionQuery = Guard.AgainstNull(sessionQuery);

    public async Task<SessionResolutionResult> ResolveAsync(HttpContext httpContext, CancellationToken cancellationToken = default)
    {
        var header = Guard.AgainstNull(httpContext).Request.Headers.Authorization.FirstOrDefault();

        if (string.IsNullOrWhiteSpace(header))
        {
            return SessionResolutionResult.None;
        }

        var tenantId = httpContext.Request.GetTenantId(_logger, _accessOptions.SystemTenantId);

        if (!tenantId.HasValue)
        {
            return SessionResolutionResult.Failure(AspNetCore.Resources.InvalidTenantIdHeaderException);
        }

        if (header.StartsWith(BearerScheme, StringComparison.OrdinalIgnoreCase))
        {
            return await ResolveBearerAsync(httpContext, header[BearerScheme.Length..].Trim(), tenantId.Value, cancellationToken);
        }

        if (header.StartsWith(SessionTokenScheme, StringComparison.OrdinalIgnoreCase))
        {
            return await ResolveSessionTokenAsync(header[SessionTokenScheme.Length..].Trim(), tenantId.Value, cancellationToken);
        }

        AspNetCore.LogMessage.InvalidAuthorizationHeader(_logger, $"The 'Authorization' header does not start with '{BearerScheme.Trim()}' or '{SessionTokenScheme.Trim()}'.");

        return SessionResolutionResult.Failure(Access.Resources.InvalidAuthorizationHeader);
    }

    private async Task<SessionResolutionResult> ResolveBearerAsync(HttpContext httpContext, string token, Guid tenantId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            AspNetCore.LogMessage.InvalidAuthorizationHeader(_logger, BearerScheme.Trim());

            return SessionResolutionResult.Failure(Access.Resources.InvalidAuthorizationHeader);
        }

        string identityName;

        if (IsIssuedByAuthorizationServer(token))
        {
            // validated in-process by OpenIddict (signature, issuer, lifetime, and an audience of `shuttle-access`)
            var authenticateResult = await httpContext.AuthenticateAsync(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);

            if (!authenticateResult.Succeeded)
            {
                AspNetCore.LogMessage.InvalidAuthorizationHeader(_logger, BearerScheme.Trim());

                // OpenIddict reports why the token was rejected (e.g. expired, or without the `shuttle-access` audience)
                var reason = authenticateResult.Properties?.GetString(OpenIddictValidationAspNetCoreConstants.Properties.ErrorDescription);

                return SessionResolutionResult.Failure(reason ?? authenticateResult.Failure?.Message ?? Access.Resources.InvalidAuthorizationHeader);
            }

            // a token issued for a session (every token this server issues) is only valid while that session exists, so
            // that deleting the session ends access at once rather than when the token expires
            if (authenticateResult.Principal.FindSessionId() is { } sessionId)
            {
                var tokenSession = await FindAsync(new Session.Specification().AddId(sessionId), cancellationToken);

                return tokenSession == null
                    ? SessionResolutionResult.Failure(Access.Resources.SessionEnded)
                    : SessionResolutionResult.Authenticated(tokenSession, tenantId);
            }

            identityName = authenticateResult.Principal.FindFirst(Claims.Name)?.Value ?? string.Empty;
        }
        else
        {
            // the signature, issuer, audience and lifetime are validated before any claim is trusted
            var tokenValidationResult = await _jwtService.ValidateTokenAsync(token);

            if (!tokenValidationResult.IsValid)
            {
                AspNetCore.LogMessage.InvalidAuthorizationHeader(_logger, BearerScheme.Trim());

                return SessionResolutionResult.Failure(tokenValidationResult.Exception?.Message ?? Access.Resources.InvalidAuthorizationHeader);
            }

            var jwtIdentity = await _jwtService.GetIdentityAsync(token);

            if (jwtIdentity == null || string.IsNullOrWhiteSpace(jwtIdentity.Name))
            {
                AspNetCore.LogMessage.IdentityNameClaimNotFound(_logger);

                return SessionResolutionResult.Failure(Access.Resources.IdentityNameClaimNotFound);
            }

            if (!jwtIdentity.IssuerOptions.IsMultiFactorSatisfied(jwtIdentity.AuthenticationMethods))
            {
                LogMessage.MultiFactorRequired(_logger, jwtIdentity.IssuerOptions.Uri, jwtIdentity.Name);

                return SessionResolutionResult.Failure(Access.Resources.MultiFactorRequired);
            }

            // checked on every request, against the identity's event stream, so that a change to the identity's sign-in
            // methods or linked logins applies at once (even to a session established before the change)
            var externalIdentityRequest = new ExternalIdentityRequest(IdentitySignInMethods.OpenId, jwtIdentity.IssuerOptions.Uri, jwtIdentity.Subject, jwtIdentity.Name, jwtIdentity.IssuerOptions.LinkByName);

            await _mediator.SendAsync(externalIdentityRequest, cancellationToken);

            switch (externalIdentityRequest.Result)
            {
                case ExternalIdentityRequestResult.Forbidden:
                {
                    LogMessage.ExternalSignInForbidden(_logger, nameof(IdentitySignInMethods.OpenId), jwtIdentity.IssuerOptions.Uri, jwtIdentity.Name);

                    return SessionResolutionResult.Failure(Access.Resources.InvalidAuthorizationHeader);
                }
                case ExternalIdentityRequestResult.Unknown:
                {
                    // the caller is authenticated, but is not a known Shuttle.Access identity, so has no session
                    return SessionResolutionResult.Authenticated(jwtIdentity.Name, tenantId);
                }
            }

            identityName = externalIdentityRequest.IdentityName;
        }

        if (string.IsNullOrWhiteSpace(identityName))
        {
            AspNetCore.LogMessage.IdentityNameClaimNotFound(_logger);

            return SessionResolutionResult.Failure(Access.Resources.IdentityNameClaimNotFound);
        }

        var session = await FindAsync(new Session.Specification().WithIdentityName(identityName), cancellationToken);

        if (session != null)
        {
            return SessionResolutionResult.Authenticated(session, tenantId);
        }

        // The bearer token identifies who the caller is, so a session can — and should — be registered for them
        // directly, rather than requiring a follow-up call to register one.
        var sessionRequest = new SessionRequest(identityName).UseDirect();

        await _mediator.SendAsync(sessionRequest, cancellationToken);

        if (!sessionRequest.HasSession)
        {
            // The identity is valid but no session could be registered for it (e.g. it is not a known
            // Shuttle.Access identity) — the caller is still authenticated, just without a session.
            return SessionResolutionResult.Authenticated(identityName, tenantId);
        }

        _sessionCache.Add(sessionRequest.Session);

        return SessionResolutionResult.Authenticated(sessionRequest.Session, tenantId);
    }

    private bool IsIssuedByAuthorizationServer(string token)
    {
        if (!_authorizationServerOptions.Enabled ||
            !Uri.TryCreate(_authorizationServerOptions.Issuer, UriKind.Absolute, out var issuer))
        {
            return false;
        }

        try
        {
            // only read here to decide which validation applies; nothing in the token is trusted until it is validated
            return Uri.TryCreate(new JsonWebToken(token).Issuer, UriKind.Absolute, out var tokenIssuer) &&
                   Uri.Compare(issuer, tokenIssuer, UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private async Task<SessionResolutionResult> ResolveSessionTokenAsync(string value, Guid tenantId, CancellationToken cancellationToken)
    {
        var match = TokenExpression.Match(value);

        if (!match.Success ||
            !Guid.TryParse(match.Groups["token"].Value, out var sessionToken))
        {
            AspNetCore.LogMessage.InvalidAuthorizationHeader(_logger, $"The 'token' value '{match.Groups["token"].Value}' provided is not a valid GUID.");

            return SessionResolutionResult.Failure(Access.Resources.InvalidAuthorizationHeader);
        }

        var session = await FindAsync(new Session.Specification().WithToken(sessionToken), cancellationToken);

        return session == null
            ? SessionResolutionResult.Failure(Access.Resources.InvalidAuthorizationHeader)
            : SessionResolutionResult.Authenticated(session, tenantId, sessionToken);
    }

    private async Task<Session?> FindAsync(Session.Specification specification, CancellationToken cancellationToken)
    {
        var session = _sessionCache.Find(specification);

        if (session != null)
        {
            return session;
        }

        session = (await _sessionQuery.SearchAsync(specification, cancellationToken)).FirstOrDefault();

        return session == null ? null : _sessionCache.Add(session);
    }
}
