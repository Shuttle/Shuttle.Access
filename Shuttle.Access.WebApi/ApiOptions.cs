namespace Shuttle.Access.WebApi;

public class ApiOptions
{
    public const string SectionName = "Shuttle:Access:Api";
    public bool AllowPasswordAuthentication { get; set; } = true;
    public string ExtensionFolder { get; set; } = "./.extension";
    public bool OAuthRegisterUnknownIdentities { get; set; } = true;
    public TimeSpan ConfigureApplicationTimeout { get; set; } = TimeSpan.FromMinutes(2);

    /// <summary>
    ///     Origins allowed to call the web API from a browser.  `*` allows any origin and must be opted into explicitly;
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