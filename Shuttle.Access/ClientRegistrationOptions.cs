namespace Shuttle.Access;

public class ClientRegistrationOptions
{
    /// <summary>
    ///     Accepts `http` redirect URIs for any client.  For development only: a production environment refuses to start
    ///     with this set.  Native clients may always use an `http` loopback IP address (RFC 8252).
    /// </summary>
    public bool AllowHttpRedirectUris { get; set; }

    /// <summary>
    ///     Clients registered when the application is configured, if they do not exist yet.  Existing clients are left as
    ///     they are.
    /// </summary>
    public List<SeedClientOptions> SeedClients { get; set; } = [];
}

public class SeedClientOptions
{
    public ClientApplicationType ApplicationType { get; set; } = ClientApplicationType.Web;
    public string ClientId { get; set; } = string.Empty;
    public ClientType ClientType { get; set; } = ClientType.Public;
    public ClientConsentType ConsentType { get; set; } = ClientConsentType.Implicit;
    public string DisplayName { get; set; } = string.Empty;
    public List<string> GrantTypes { get; set; } = [];

    /// <summary>
    ///     The name of the identity the client acts as for the `client_credentials` grant type.  The identity is
    ///     registered (activated, without a password) when it does not exist.
    /// </summary>
    public string IdentityName { get; set; } = string.Empty;

    public List<string> PostLogoutRedirectUris { get; set; } = [];
    public List<string> RedirectUris { get; set; } = [];
    public List<string> Scopes { get; set; } = [];

    /// <summary>
    ///     A fixed secret for a confidential client.  For development only: a production environment refuses to start
    ///     with a seed client secret.
    /// </summary>
    public string Secret { get; set; } = string.Empty;
}
