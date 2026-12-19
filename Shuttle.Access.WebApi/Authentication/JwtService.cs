using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Shuttle.Contract;

namespace Shuttle.Access.WebApi;

public class JwtService(IOptions<AccessAuthenticationOptions> accessAuthenticationOptions, IHttpClientFactory httpClientFactory, ILogger<JwtService>? logger, TimeProvider? timeProvider = null)
    : IJwtService
{
    private static readonly MemoryCache Cache = new(new MemoryCacheOptions());
    private static readonly ConcurrentDictionary<string, DateTimeOffset> LastFetched = new();

    private readonly AccessAuthenticationOptions _accessAuthenticationOptions = Guard.AgainstNull(Guard.AgainstNull(accessAuthenticationOptions).Value);
    private readonly IHttpClientFactory _httpClientFactory = Guard.AgainstNull(httpClientFactory);
    private readonly JsonWebTokenHandler _jwtHandler = new();
    private readonly ILogger<JwtService> _logger = logger ?? NullLogger<JwtService>.Instance;
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async ValueTask<JwtIdentity?> GetIdentityAsync(string token)
    {
        var jsonWebToken = _jwtHandler.ReadJsonWebToken(Guard.AgainstEmpty(token));
        var issuerOptions = GetOptions(jsonWebToken);

        if (issuerOptions == null)
        {
            await IssuerOptionsUnavailableAsync(jsonWebToken);
            return null;
        }

        LogMessage.JwtIssuerOptionsAvailable(_logger, GetLoggableToken(jsonWebToken, issuerOptions));
        await _accessAuthenticationOptions.JwtIssuerOptionsAvailable.InvokeAsync(new(jsonWebToken, issuerOptions));

        Claim? claim = null;

        foreach (var identityNameClaimType in issuerOptions.IdentityNameClaimTypes)
        {
            claim = jsonWebToken.Claims.FirstOrDefault(item => item.Type.Equals(identityNameClaimType, StringComparison.InvariantCultureIgnoreCase));

            if (claim != null)
            {
                break;
            }
        }

        if (claim != null)
        {
            LogMessage.JwtIdentityNameClaimFound(_logger, claim.Type, claim.Value);
        }
        else
        {
            LogMessage.JwtIdentityNameClaimNotFound(_logger, string.Join(", ", issuerOptions.IdentityNameClaimTypes));
        }

        var subject = string.IsNullOrWhiteSpace(issuerOptions.SubjectClaimType)
            ? string.Empty
            : jsonWebToken.Claims.FirstOrDefault(item => item.Type.Equals(issuerOptions.SubjectClaimType, StringComparison.InvariantCultureIgnoreCase))?.Value ?? string.Empty;

        var authenticationMethods = jsonWebToken.Claims
            .Where(item => item.Type.Equals("amr", StringComparison.InvariantCultureIgnoreCase))
            .Select(item => item.Value)
            .ToList();

        return new(issuerOptions, claim?.Value ?? string.Empty, subject, authenticationMethods);
    }

    public async Task<TokenValidationResult> ValidateTokenAsync(string token)
    {
        JsonWebToken jwt;

        try
        {
            jwt = _jwtHandler.ReadJsonWebToken(Guard.AgainstEmpty(token));
        }
        catch (Exception ex) when (ex is ArgumentException or SecurityTokenMalformedException)
        {
            return new() { Exception = new SecurityTokenMalformedException(Access.Resources.InvalidAuthorizationHeader, ex) };
        }

        var options = GetOptions(jwt);

        if (options == null)
        {
            await IssuerOptionsUnavailableAsync(jwt);

            return new()
            {
                Exception = new InvalidOperationException(string.Format(Access.Resources.IssuerNotFoundException, jwt.Issuer, string.Join(',', jwt.Audiences ?? [])))
            };
        }

        var result = await ValidateTokenAsync(token, options, await GetSigningKeysAsync(options, false));

        if (result.IsValid || result.Exception is not SecurityTokenSignatureKeyNotFoundException)
        {
            return result;
        }

        // the token is signed with a key that is not in the cached set, typically because the issuer has rotated its keys
        var refreshedKeys = await GetSigningKeysAsync(options, true);

        return refreshedKeys == null
            ? result
            : await ValidateTokenAsync(token, options, refreshedKeys);
    }

    private Task<TokenValidationResult> ValidateTokenAsync(string token, IssuerOptions options, IEnumerable<SecurityKey>? keys)
    {
        var validationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = options.Uri,
            ValidateAudience = options.RequireAudience || options.Audiences.Count > 0,
            ValidAudiences = options.Audiences,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            ValidateIssuerSigningKey = true,
            ClockSkew = options.ClockSkew,
            IssuerSigningKeys = keys ?? []
        };

        return _jwtHandler.ValidateTokenAsync(token, validationParameters);
    }

    private string GetLoggableToken(JsonWebToken jsonWebToken, IssuerOptions? issuerOptions)
    {
        if (_accessAuthenticationOptions.InsecureModeEnabled)
        {
            // never the signature, so that a logged token cannot be replayed
            return $"{jsonWebToken.EncodedHeader}.{jsonWebToken.EncodedPayload}";
        }

        var nameClaims = string.Join(", ", jsonWebToken.Claims
            .Where(c => issuerOptions?.IdentityNameClaimTypes
                .Any(t => t.Equals(c.Type, StringComparison.InvariantCultureIgnoreCase)) == true)
            .Select(c => $"{c.Type}={c.Value}"));

        return $"iss={jsonWebToken.Issuer}, sub={jsonWebToken.Subject}, jti={jsonWebToken.Id}{(string.IsNullOrEmpty(nameClaims) ? string.Empty : $", {nameClaims}")}";
    }

    private IssuerOptions? GetOptions(JsonWebToken jwt)
    {
        return _accessAuthenticationOptions.Issuers.FirstOrDefault(item =>
            item.Uri.Equals(jwt.Issuer, StringComparison.CurrentCultureIgnoreCase) &&
            (
                !item.Audiences.Any() ||
                item.Audiences.Intersect(jwt.Audiences).Any()
            ));
    }

    /// <returns>
    ///     The signing keys, or `null` when <paramref name="refresh" /> is requested but the minimum interval since the
    ///     last fetch has not yet elapsed.
    /// </returns>
    private async Task<IEnumerable<SecurityKey>?> GetSigningKeysAsync(IssuerOptions options, bool refresh)
    {
        var now = _timeProvider.GetUtcNow();

        if (!refresh && Cache.TryGetValue(options.JwksUri, out IEnumerable<SecurityKey>? cachedKeys))
        {
            return cachedKeys!;
        }

        if (refresh &&
            LastFetched.TryGetValue(options.JwksUri, out var lastFetched) &&
            now - lastFetched < options.JwksRefreshMinimumInterval)
        {
            return null;
        }

        LastFetched[options.JwksUri] = now;

        var httpClient = _httpClientFactory.CreateClient("Shuttle.OAuth");

        using var response = await httpClient.GetAsync(options.JwksUri);

        if (!response.IsSuccessStatusCode)
        {
            LogMessage.JwksUnavailable(_logger, options.JwksUri, (int)response.StatusCode);

            // keep using the previously cached keys (if any) rather than failing every request
            return Cache.TryGetValue(options.JwksUri, out IEnumerable<SecurityKey>? previousKeys) ? previousKeys : [];
        }

        var cacheControlHeader = response.Headers.CacheControl;
        var cacheDuration = cacheControlHeader?.MaxAge.HasValue == true
            ? cacheControlHeader.MaxAge.Value
            : options.SigningKeyCacheDuration;

        var keys = new JsonWebKeySet(await response.Content.ReadAsStringAsync()).GetSigningKeys();

        Cache.Set(options.JwksUri, keys, cacheDuration);

        return keys;
    }

    private async Task IssuerOptionsUnavailableAsync(JsonWebToken jsonWebToken)
    {
        LogMessage.JwtIssuerOptionsUnavailable(_logger, GetLoggableToken(jsonWebToken, null));
        await _accessAuthenticationOptions.JwtIssuerOptionsUnavailable.InvokeAsync(new(jsonWebToken));
    }
}
