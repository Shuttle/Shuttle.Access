using System.Security.Cryptography.X509Certificates;

namespace Shuttle.Access.WebApi;

/// <summary>
///     The OAuth2 / OpenID Connect authorization server hosted by the web API (`Shuttle:Access:AuthorizationServer`).
/// </summary>
public class AuthorizationServerOptions
{
    public const string SectionName = "Shuttle:Access:AuthorizationServer";

    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(10);
    public AuthorizationServerDevelopmentOptions Development { get; set; } = new();
    public bool Enabled { get; set; }
    public List<CertificateOptions> EncryptionCertificates { get; set; } = [];

    /// <summary>
    ///     The absolute issuer URI, which is always taken from configuration and never from the request.
    /// </summary>
    public string Issuer { get; set; } = string.Empty;

    /// <summary>
    ///     How long expired or revoked tokens and authorizations are kept before they are pruned.
    /// </summary>
    public TimeSpan PruneAfter { get; set; } = TimeSpan.FromDays(14);

    /// <summary>
    ///     How often tokens and authorizations are pruned; <see cref="TimeSpan.Zero" /> disables pruning.
    /// </summary>
    public TimeSpan PruneInterval { get; set; } = TimeSpan.FromHours(1);

    public List<CertificateOptions> SigningCertificates { get; set; } = [];
}

public class AuthorizationServerDevelopmentOptions
{
    /// <summary>
    ///     Accepts `http` (for the issuer and the endpoints).  Refused in production.
    /// </summary>
    public bool AllowHttp { get; set; }

    public bool Enabled { get; set; }

    /// <summary>
    ///     Uses OpenIddict's development signing and encryption certificates, which are created in (and reused from)
    ///     the current user's certificate store.
    /// </summary>
    public bool UseDevelopmentCertificates { get; set; }

    /// <summary>
    ///     Uses keys that exist only for the lifetime of the process, so issued tokens are invalid after a restart.
    /// </summary>
    public bool UseEphemeralKeys { get; set; }
}

/// <summary>
///     A certificate loaded either from a PKCS #12 file (<see cref="Path" />) or from a certificate store
///     (<see cref="Thumbprint" />).
/// </summary>
public class CertificateOptions
{
    public string Password { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public StoreLocation StoreLocation { get; set; } = StoreLocation.CurrentUser;
    public StoreName StoreName { get; set; } = StoreName.My;
    public string Thumbprint { get; set; } = string.Empty;
}
