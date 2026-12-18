using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Shuttle.Contract;

namespace Shuttle.Access.AspNetCore;

/// <summary>
///     Validates access tokens against the Shuttle.Access authorization server's discovery document and JSON Web Key
///     Set (`{BaseAddress}/.well-known/openid-configuration`), which are cached and refreshed when a token is signed
///     with an unknown key (i.e. after the server rotated its keys).
/// </summary>
public class AccessTokenValidator : IAccessTokenValidator
{
    public const string HttpClientName = "Shuttle.Access.Metadata";

    private readonly IConfigurationManager<OpenIdConnectConfiguration> _configurationManager;
    private readonly AccessAuthorizationOptions _options;
    private readonly JsonWebTokenHandler _tokenHandler = new() { MapInboundClaims = false };

    public AccessTokenValidator(IOptions<AccessAuthorizationOptions> accessAuthorizationOptions, IHttpClientFactory httpClientFactory)
        : this(accessAuthorizationOptions, CreateConfigurationManager(Guard.AgainstNull(Guard.AgainstNull(accessAuthorizationOptions).Value), Guard.AgainstNull(httpClientFactory)))
    {
    }

    public AccessTokenValidator(IOptions<AccessAuthorizationOptions> accessAuthorizationOptions, IConfigurationManager<OpenIdConnectConfiguration> configurationManager)
    {
        _options = Guard.AgainstNull(Guard.AgainstNull(accessAuthorizationOptions).Value);
        _configurationManager = Guard.AgainstNull(configurationManager);
    }

    public async Task<bool> IsAccessTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        if (!_tokenHandler.CanReadToken(token))
        {
            return false;
        }

        string issuer;

        try
        {
            issuer = _tokenHandler.ReadJsonWebToken(token).Issuer;
        }
        catch (ArgumentException)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(issuer))
        {
            return false;
        }

        var configuration = await _configurationManager.GetConfigurationAsync(cancellationToken);

        return IssuersMatch(configuration.Issuer, issuer);
    }

    public async Task<AccessTokenValidationResult> ValidateAsync(string token, CancellationToken cancellationToken = default)
    {
        Guard.AgainstEmpty(token);

        var result = await ValidateAsync(token, await _configurationManager.GetConfigurationAsync(cancellationToken));

        if (result.Exception is SecurityTokenSignatureKeyNotFoundException)
        {
            // the server may have rotated its keys since the key set was cached
            _configurationManager.RequestRefresh();

            result = await ValidateAsync(token, await _configurationManager.GetConfigurationAsync(cancellationToken));
        }

        return result.IsValid
            ? AccessTokenValidationResult.Success(result.ClaimsIdentity)
            : AccessTokenValidationResult.Failure(result.Exception?.Message ?? Access.Resources.InvalidAuthorizationHeader);
    }

    private static IConfigurationManager<OpenIdConnectConfiguration> CreateConfigurationManager(AccessAuthorizationOptions options, IHttpClientFactory httpClientFactory)
    {
        var baseAddress = Guard.AgainstEmpty(options.BaseAddress, nameof(AccessAuthorizationOptions.BaseAddress)).TrimEnd('/');

        return new ConfigurationManager<OpenIdConnectConfiguration>(
            $"{baseAddress}/.well-known/openid-configuration",
            new OpenIdConnectConfigurationRetriever(),
            new HttpDocumentRetriever(httpClientFactory.CreateClient(HttpClientName)) { RequireHttps = options.RequireHttpsMetadata });
    }

    private static bool IssuersMatch(string expected, string actual)
    {
        return string.Equals(expected.TrimEnd('/'), actual.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
    }

    private Task<TokenValidationResult> ValidateAsync(string token, OpenIdConnectConfiguration configuration)
    {
        return _tokenHandler.ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = configuration.Issuer,
            ValidAudience = _options.Audience,
            IssuerSigningKeys = configuration.SigningKeys,
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            // OpenIddict marks access tokens with the `at+jwt` type
            ValidTypes = ["at+jwt", "JWT"],
            ClockSkew = TimeSpan.FromMinutes(1)
        });
    }
}
