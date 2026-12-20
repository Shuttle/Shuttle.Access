using System.Net.Http.Headers;
using System.Security.Authentication;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Shuttle.Contract;

namespace Shuttle.Access.RestClient;

/// <summary>
///     Authenticates this application as an OAuth2 client, using the `client_credentials` grant against the
///     Shuttle.Access authorization server.  The access token is cached (the interceptor is a singleton) and renewed
///     before it expires.
/// </summary>
public class ClientCredentialsAuthenticationInterceptor(IOptions<AccessClientOptions> accessClientOptions, IOptions<ClientCredentialsAuthenticationInterceptorOptions> clientCredentialsAuthenticationInterceptorOptions, IHttpClientFactory httpClientFactory, TimeProvider? timeProvider = null)
    : IAuthenticationInterceptor
{
    public const string HttpClientName = "ClientCredentialsAuthenticationProvider";

    private readonly SemaphoreSlim _lock = new(1, 1);
    private DateTimeOffset _expiresAt = DateTimeOffset.MinValue;
    private string _token = string.Empty;
    private string _tokenEndpoint = string.Empty;

    public async Task ConfigureAsync(HttpRequestMessage httpRequestMessage, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(httpRequestMessage);

        var options = Guard.AgainstNull(clientCredentialsAuthenticationInterceptorOptions.Value);

        if (options.TenantId.HasValue)
        {
            httpRequestMessage.Headers.Add(AccessClient.TenantIdHeaderName, $"{options.TenantId.Value:D}");
        }

        httpRequestMessage.Headers.Authorization = new("Bearer", await GetTokenAsync(options, cancellationToken));
    }

    private static string Encode(string value)
    {
        // RFC 6749 §2.3.1: the client id and secret are form-url-encoded before they are combined
        return Uri.EscapeDataString(value).Replace("%20", "+");
    }

    private async Task<string> GetTokenAsync(ClientCredentialsAuthenticationInterceptorOptions options, CancellationToken cancellationToken)
    {
        var now = (timeProvider ?? TimeProvider.System).GetUtcNow();

        await _lock.WaitAsync(cancellationToken);

        try
        {
            if (_expiresAt > now.Add(accessClientOptions.Value.RenewToleranceTimeSpan))
            {
                return _token;
            }

            var tokenEndpoint = await GetTokenEndpointAsync(options, cancellationToken);

            using var request = new HttpRequestMessage(HttpMethod.Post, tokenEndpoint);

            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Encode(options.ClientId)}:{Encode(options.ClientSecret)}")));

            var parameters = new Dictionary<string, string> { ["grant_type"] = "client_credentials" };

            if (!string.IsNullOrWhiteSpace(options.Scope))
            {
                parameters["scope"] = options.Scope;
            }

            request.Content = new FormUrlEncodedContent(parameters);

            using var response = await httpClientFactory.CreateClient(HttpClientName).SendAsync(request, cancellationToken);

            var tokenResponse = JsonSerializer.Deserialize<TokenResponse>(await response.Content.ReadAsStringAsync(cancellationToken));

            if (!response.IsSuccessStatusCode || string.IsNullOrWhiteSpace(tokenResponse?.AccessToken))
            {
                throw new AuthenticationException(string.IsNullOrWhiteSpace(tokenResponse?.Error)
                    ? $"The token request failed with status code {(int)response.StatusCode} ({response.ReasonPhrase})."
                    : $"The token request failed: {tokenResponse.Error} ({tokenResponse.ErrorDescription}).");
            }

            _token = tokenResponse.AccessToken;
            _expiresAt = now.AddSeconds(tokenResponse.ExpiresIn ?? 0);

            return _token;
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<string> GetTokenEndpointAsync(ClientCredentialsAuthenticationInterceptorOptions options, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(options.TokenEndpoint))
        {
            return options.TokenEndpoint;
        }

        if (!string.IsNullOrWhiteSpace(_tokenEndpoint))
        {
            return _tokenEndpoint;
        }

        var discoveryDocument = $"{accessClientOptions.Value.BaseAddress.TrimEnd('/')}/.well-known/openid-configuration";

        using var response = await httpClientFactory.CreateClient(HttpClientName).GetAsync(discoveryDocument, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new AuthenticationException($"The discovery document '{discoveryDocument}' could not be retrieved (status code {(int)response.StatusCode}).");
        }

        var configuration = JsonSerializer.Deserialize<DiscoveryDocument>(await response.Content.ReadAsStringAsync(cancellationToken));

        _tokenEndpoint = string.IsNullOrWhiteSpace(configuration?.TokenEndpoint)
            ? throw new AuthenticationException($"The discovery document '{discoveryDocument}' has no 'token_endpoint'.")
            : configuration.TokenEndpoint;

        return _tokenEndpoint;
    }

    private class DiscoveryDocument
    {
        [JsonPropertyName("token_endpoint")]
        public string? TokenEndpoint { get; set; }
    }

    private class TokenResponse
    {
        [JsonPropertyName("access_token")]
        public string? AccessToken { get; set; }

        [JsonPropertyName("error")]
        public string? Error { get; set; }

        [JsonPropertyName("error_description")]
        public string? ErrorDescription { get; set; }

        [JsonPropertyName("expires_in")]
        public int? ExpiresIn { get; set; }
    }
}
