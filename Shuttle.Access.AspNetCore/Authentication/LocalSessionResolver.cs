using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shuttle.Contract;

namespace Shuttle.Access.AspNetCore;

/// <summary>
///     Validates bearer tokens issued by the Shuttle.Access authorization server in-process
///     (<see cref="AccessTokenValidation.Local" />).  The session behind the token's `sid` — with its permissions — is
///     fetched from the Shuttle.Access web API once and cached, so that only the first request of a session (and the
///     first after a published session change) calls Shuttle.Access.  Every other credential is delegated to
///     <see cref="DelegatedSessionResolver" />.
/// </summary>
public class LocalSessionResolver(
    IOptions<AccessOptions> accessOptions,
    IOptions<AccessAuthorizationOptions> accessAuthorizationOptions,
    IAccessTokenValidator accessTokenValidator,
    IRevokedSessionStore revokedSessionStore,
    IDelegatedSessionCache delegatedSessionCache,
    IHttpClientFactory httpClientFactory,
    DelegatedSessionResolver delegatedSessionResolver,
    ILogger<LocalSessionResolver>? logger = null) : ISessionResolver
{
    private const string BearerScheme = "Bearer ";
    private const string SelfPath = "/v1/sessions/self";

    public const string SessionIdClaim = "sid";

    private readonly AccessAuthorizationOptions _accessAuthorizationOptions = Guard.AgainstNull(Guard.AgainstNull(accessAuthorizationOptions).Value);
    private readonly AccessOptions _accessOptions = Guard.AgainstNull(Guard.AgainstNull(accessOptions).Value);
    private readonly ILogger<LocalSessionResolver> _logger = logger ?? NullLogger<LocalSessionResolver>.Instance;

    public async Task<SessionResolutionResult> ResolveAsync(HttpContext httpContext, CancellationToken cancellationToken = default)
    {
        var header = Guard.AgainstNull(httpContext).Request.Headers.Authorization.FirstOrDefault();

        if (string.IsNullOrWhiteSpace(header) || !header.StartsWith(BearerScheme, StringComparison.OrdinalIgnoreCase))
        {
            return await delegatedSessionResolver.ResolveAsync(httpContext, cancellationToken);
        }

        var token = header[BearerScheme.Length..].Trim();

        if (!await accessTokenValidator.IsAccessTokenAsync(token, cancellationToken))
        {
            // e.g. a token of an external issuer, which only the Shuttle.Access web API validates
            return await delegatedSessionResolver.ResolveAsync(httpContext, cancellationToken);
        }

        var tenantId = httpContext.Request.GetTenantId(_logger, _accessOptions.SystemTenantId);

        if (!tenantId.HasValue)
        {
            return SessionResolutionResult.Failure(Resources.InvalidTenantIdHeaderException);
        }

        var validationResult = await accessTokenValidator.ValidateAsync(token, cancellationToken);

        if (!validationResult.IsValid)
        {
            return await FailureAsync(validationResult.FailureMessage);
        }

        if (!Guid.TryParse(validationResult.Identity.FindFirst(SessionIdClaim)?.Value, out var sessionId))
        {
            return await FailureAsync(Access.Resources.InvalidAuthorizationHeader);
        }

        var issuedAt = long.TryParse(validationResult.Identity.FindFirst("iat")?.Value, out var iat)
            ? DateTimeOffset.FromUnixTimeSeconds(iat)
            : DateTimeOffset.MinValue;

        if (revokedSessionStore.IsRevoked(sessionId, issuedAt))
        {
            return await FailureAsync(Access.Resources.SessionEnded);
        }

        var cacheKey = $"sid:{sessionId:D}";

        var session = delegatedSessionCache.Find(cacheKey);

        if (session == null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, SelfPath);

            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var response = await httpClientFactory.CreateClient(DelegatedSessionResolver.HttpClientName).SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                LogMessage.InvalidAuthorizationHeader(_logger, $"The Shuttle.Access web API returned '{(int)response.StatusCode}' for '{SelfPath}'.");

                return await FailureAsync(Access.Resources.InvalidAuthorizationHeader);
            }

            var content = await response.Content.ReadFromJsonAsync<WebApi.Contracts.v1.Session>(cancellationToken);

            if (content == null || content.Id != sessionId)
            {
                return await FailureAsync(Access.Resources.InvalidAuthorizationHeader);
            }

            session = delegatedSessionCache.Add(cacheKey, SessionMapper.Map(content));
        }

        await _accessAuthorizationOptions.SessionAvailable.InvokeAsync(new(session), cancellationToken);

        return SessionResolutionResult.Authenticated(session, tenantId.Value);

        async Task<SessionResolutionResult> FailureAsync(string message)
        {
            await _accessAuthorizationOptions.SessionUnavailable.InvokeAsync(new("Caller", "(caller)"), cancellationToken);

            return SessionResolutionResult.Failure(message);
        }
    }
}
