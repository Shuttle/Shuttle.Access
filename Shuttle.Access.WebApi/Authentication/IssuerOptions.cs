namespace Shuttle.Access.WebApi;

public class IssuerOptions
{
    public List<string> Audiences { get; set; } = [];
    public TimeSpan ClockSkew { get; set; } = TimeSpan.FromMinutes(5);
    public List<string> IdentityNameClaimTypes { get; set; } = [];
    public string JwksUri { get; set; } = string.Empty; // JSON Web Key Store

    /// <summary>
    ///     Minimum time between two JWKS fetches triggered by a token signed with a key that is not (yet) in the cached
    ///     key set — e.g. right after the issuer rotated its keys.
    /// </summary>
    public TimeSpan JwksRefreshMinimumInterval { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    ///     When `true` (the default) at least one entry in <see cref="Audiences" /> is required, so that a token issued by
    ///     this issuer for some other application is never accepted.  Set to `false` only for an issuer that is known to
    ///     issue tokens exclusively for Shuttle.Access.
    /// </summary>
    public bool RequireAudience { get; set; } = true;
    public TimeSpan SigningKeyCacheDuration { get; set; } = TimeSpan.FromHours(1);
    public string Uri { get; set; } = string.Empty;
}
