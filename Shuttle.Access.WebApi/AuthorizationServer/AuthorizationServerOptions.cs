using System.Security.Cryptography.X509Certificates;

namespace Shuttle.Access.WebApi;

/// <summary>
///     The OAuth2 / OpenID Connect authorization server hosted by the web API (`Shuttle:Access:AuthorizationServer`).
/// </summary>
public class AuthorizationServerOptions
{
    public const string SectionName = "Shuttle:Access:AuthorizationServer";

    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(10);
    public TimeSpan AuthorizationCodeLifetime { get; set; } = TimeSpan.FromMinutes(1);
    public AuthorizationServerDataProtectionOptions DataProtection { get; set; } = new();
    public AuthorizationServerDevelopmentOptions Development { get; set; } = new();
    public bool Enabled { get; set; }
    public List<CertificateOptions> EncryptionCertificates { get; set; } = [];
    public TimeSpan IdentityTokenLifetime { get; set; } = TimeSpan.FromMinutes(10);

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

    public TimeSpan RefreshTokenLifetime { get; set; } = TimeSpan.FromDays(14);

    /// <summary>
    ///     Requires PKCE of confidential clients as well; public clients always have to use it.  Only switch this off
    ///     for clients that cannot send a code challenge, such as the OpenID Foundation conformance suite.
    /// </summary>
    public bool RequirePkceForConfidentialClients { get; set; } = true;

    /// <summary>
    ///     How long a refresh token that has been redeemed may still be redeemed again (e.g. by concurrent requests);
    ///     rotation otherwise makes each refresh token single-use.
    /// </summary>
    public TimeSpan RefreshTokenReuseLeeway { get; set; } = TimeSpan.FromSeconds(30);

    public AuthorizationServerSignInOptions SignIn { get; set; } = new();

    public List<CertificateOptions> SigningCertificates { get; set; } = [];

    /// <summary>
    ///     Stores refresh tokens in the database and hands out only a reference to them, so that a refresh token can be
    ///     revoked (e.g. when the session it belongs to is deleted).
    /// </summary>
    public bool UseReferenceRefreshTokens { get; set; } = true;
}

/// <summary>
///     The interactive sign-in on the issuer's origin (`/signin`), which is remembered in a cookie.
/// </summary>
public class AuthorizationServerSignInOptions
{
    /// <summary>
    ///     The name of the sign-in cookie.  The `__Host-` prefix requires `https`, so while
    ///     `Development:AllowHttp` is set the prefix is dropped.
    /// </summary>
    public string CookieName { get; set; } = "__Host-shuttle-access";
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
///     The ASP.NET Core Data Protection key ring, which protects the sign-in cookie and the antiforgery tokens of the
///     sign-in pages.  Every instance of the web API has to share it.
/// </summary>
public class AuthorizationServerDataProtectionOptions
{
    /// <summary>
    ///     Isolates the key ring; every instance of the web API has to use the same name.
    /// </summary>
    public string ApplicationName { get; set; } = "Shuttle.Access";

    /// <summary>
    ///     A certificate that encrypts the keys at rest (instead of <see cref="KeyVaultKeyIdentifier" />).
    /// </summary>
    public CertificateOptions? Certificate { get; set; }

    /// <summary>
    ///     The identifier of an Azure Key Vault key that wraps the keys at rest, e.g.
    ///     `https://kv.vault.azure.net/keys/access-data-protection`.
    /// </summary>
    public string KeyVaultKeyIdentifier { get; set; } = string.Empty;

    /// <summary>
    ///     Stores the key ring in the `access.DataProtectionKey` table.  Required outside development.
    /// </summary>
    public bool PersistKeysToDatabase { get; set; }

    /// <summary>
    ///     Previous certificates that still decrypt keys protected before <see cref="Certificate" /> was replaced.
    /// </summary>
    public List<CertificateOptions> PreviousCertificates { get; set; } = [];
}

/// <summary>
///     A certificate loaded from exactly one of: Azure Key Vault (<see cref="KeyVaultUri" /> and
///     <see cref="CertificateName" />), a PKCS #12 file (<see cref="Path" />) or a certificate store
///     (<see cref="Thumbprint" />).
/// </summary>
public class CertificateOptions
{
    /// <summary>
    ///     When a signing or encryption certificate starts being used.  Until then it is only published in the JSON Web
    ///     Key Set (signing) or used to decrypt (encryption), so that it can be rolled out before it is used — see the
    ///     key rotation runbook.
    /// </summary>
    public DateTimeOffset? ActivateAt { get; set; }

    public string CertificateName { get; set; } = string.Empty;

    /// <summary>
    ///     The vault, e.g. `https://kv.vault.azure.net/`.  The web API authenticates with `DefaultAzureCredential`
    ///     (e.g. a managed identity, selected with `AZURE_CLIENT_ID`), which needs the `Key Vault Secrets User` role
    ///     (`secrets/get`) to download a certificate with its private key.
    /// </summary>
    public string KeyVaultUri { get; set; } = string.Empty;

    public string Password { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public StoreLocation StoreLocation { get; set; } = StoreLocation.CurrentUser;
    public StoreName StoreName { get; set; } = StoreName.My;
    public string Thumbprint { get; set; } = string.Empty;

    /// <summary>
    ///     The Key Vault certificate version; the latest version when empty.  Pin it for signing certificates, since a
    ///     renewal in the vault otherwise becomes the signing key at the next start, before it has been published.
    /// </summary>
    public string Version { get; set; } = string.Empty;
}
