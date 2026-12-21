namespace Shuttle.Access.WebApi;

public class ApiOptions
{
    public const string SectionName = "Shuttle:Access:Api";
    public bool AllowPasswordAuthentication { get; set; } = true;
    public string ExtensionFolder { get; set; } = "./.extension";
    public bool OAuthRegisterUnknownIdentities { get; set; } = true;

    /// <summary>
    ///     How a sign-in through each Shuttle.OAuth provider (by provider name, as in `Shuttle:OAuth:Providers`) is matched to
    ///     an identity.  A provider that is not listed links by name and has no subject identifier.
    /// </summary>
    public Dictionary<string, OAuthSignInOptions> OAuthSignIn { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public OAuthSignInOptions GetOAuthSignInOptions(string provider)
    {
        return OAuthSignIn.TryGetValue(provider, out var options) ? options : new();
    }

    public TimeSpan ConfigureApplicationTimeout { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>
    ///     Origins allowed to call the web API from a browser, configured as an array or as a single comma-separated string
    ///     (resolved in `Program`, since the configuration binder ignores a plain string for a list).  `*` allows any origin and must be opted into explicitly;
    ///     when the list is empty any origin is allowed in the `Development` environment only, and none otherwise.
    /// </summary>
    public List<string> AllowedCorsOrigins { get; set; } = [];

    /// <summary>
    ///     Requests permitted per client IP address within <see cref="SignInRateLimitWindow" /> on the credential
    ///     endpoints (session registration, OAuth callbacks, password reset).
    /// </summary>
    public int SignInRateLimitPermitLimit { get; set; } = 20;

    public TimeSpan SignInRateLimitWindow { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    ///     The reverse proxies (e.g. the TLS-terminating ingress) whose `X-Forwarded-For` / `X-Forwarded-Proto` headers are
    ///     trusted.  Behind a proxy this is required: the authorization server refuses requests that do not arrive over
    ///     `https`, and the sign-in rate limit is partitioned by the caller's IP address.
    /// </summary>
    public ForwardedHeadersOptions ForwardedHeaders { get; set; } = new();

    public class OAuthSignInOptions
    {
        /// <summary>
        ///     When `true` (the default) an account at the provider that is not yet linked to an identity is linked to the
        ///     identity whose name the provider reports (`Data.IdentityPropertyName`).  Set to `false` unless the provider
        ///     verifies that name (e.g. a verified email address): an account is then used only by the identity it was
        ///     registered with, and an identity that is known by the name already may not sign in through the provider.
        /// </summary>
        public bool LinkByName { get; set; } = true;

        /// <summary>
        ///     The property of the provider's user data that holds the account's stable identifier, e.g. `id` (GitHub,
        ///     Microsoft Graph) or `sub` (an OpenID Connect `userinfo` endpoint).  Empty: the account is matched by name only,
        ///     which requires <see cref="LinkByName" />.
        /// </summary>
        public string SubjectPropertyName { get; set; } = string.Empty;
    }

    public class ForwardedHeadersOptions
    {
        /// <summary>
        ///     The IP addresses of trusted proxies, e.g. `10.0.0.4`.
        /// </summary>
        public List<string> KnownProxies { get; set; } = [];

        /// <summary>
        ///     The networks of trusted proxies in CIDR notation, e.g. `10.0.0.0/23` (the infrastructure subnet of an Azure
        ///     Container Apps environment).
        /// </summary>
        public List<string> KnownNetworks { get; set; } = [];
    }
}