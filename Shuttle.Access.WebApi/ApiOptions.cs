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
}