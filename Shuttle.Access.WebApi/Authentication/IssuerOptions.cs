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

    /// <summary>
    ///     When `true` (the default) a token whose subject is not yet linked to an identity is linked to the identity named
    ///     by <see cref="IdentityNameClaimTypes" />.  Set to `false` unless the issuer verifies that name: a subject is then
    ///     used only by the identity it was linked to.
    /// </summary>
    public bool LinkByName { get; set; } = true;

    /// <summary>
    ///     The `amr` (authentication methods) values that show that multi-factor authentication was used; see
    ///     <see cref="RequireMultiFactor" />.  Defaults to the RFC 8176 values `mfa`, `otp`, `hwk`, `swk` and `fpt`.
    /// </summary>
    public List<string> MultiFactorAmrValues { get; set; } = ["mfa", "otp", "hwk", "swk", "fpt"];

    /// <summary>
    ///     When `true` a token is accepted only when its `amr` claim holds one of the <see cref="MultiFactorAmrValues" />,
    ///     i.e. the issuer applied multi-factor authentication.
    /// </summary>
    public bool RequireMultiFactor { get; set; }

    /// <summary>
    ///     The claim that holds the stable identifier of the token's subject.  Defaults to `sub`.
    /// </summary>
    public string SubjectClaimType { get; set; } = "sub";

    public bool IsMultiFactorSatisfied(IEnumerable<string> authenticationMethods)
    {
        return !RequireMultiFactor || authenticationMethods.Any(method => MultiFactorAmrValues.Contains(method, StringComparer.OrdinalIgnoreCase));
    }
    public TimeSpan SigningKeyCacheDuration { get; set; } = TimeSpan.FromHours(1);
    public string Uri { get; set; } = string.Empty;
}
