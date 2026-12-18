namespace Shuttle.Access.RestClient;

public class ClientCredentialsAuthenticationInterceptorOptions
{
    public const string SectionName = "Shuttle:Access:Client:ClientCredentialsAuthenticationInterceptor";

    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;

    /// <summary>
    ///     The scope(s) requested, separated by spaces.  The default, `access`, is what Shuttle.Access (and applications
    ///     secured by `Shuttle.Access.AspNetCore`) require.
    /// </summary>
    public string Scope { get; set; } = "access";

    public Guid? TenantId { get; set; }

    /// <summary>
    ///     The token endpoint; when empty it is read from the authorization server's discovery document at
    ///     `{BaseAddress}/.well-known/openid-configuration`.
    /// </summary>
    public string TokenEndpoint { get; set; } = string.Empty;
}
