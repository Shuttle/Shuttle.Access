namespace Shuttle.Access.WebApi.Contracts.v1;

public class Client
{
    public int ApplicationType { get; set; }
    public string ApplicationTypeName { get; set; } = string.Empty;
    public string ClientId { get; set; } = string.Empty;
    public int ClientType { get; set; }
    public string ClientTypeName { get; set; } = string.Empty;
    public int ConsentType { get; set; }
    public string ConsentTypeName { get; set; } = string.Empty;
    public DateTimeOffset? SecretSetAt { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public List<string> GrantTypes { get; set; } = [];
    public bool HasSecret { get; set; }
    public Guid Id { get; set; }
    public Guid? IdentityId { get; set; }
    public string IdentityName { get; set; } = string.Empty;
    public string JsonWebKeySet { get; set; } = string.Empty;
    public List<string> PostLogoutRedirectUris { get; set; } = [];
    public List<string> RedirectUris { get; set; } = [];
    public List<string> Scopes { get; set; } = [];
    public DateTimeOffset? SecretExpiresAt { get; set; }
    public int Status { get; set; }
    public string StatusName { get; set; } = string.Empty;

    public class Specification
    {
        public List<string> ClientIds { get; set; } = [];
        public List<Guid> Ids { get; set; } = [];

        /// <summary>
        ///     Matches part of the client id or the display name.
        /// </summary>
        public string Match { get; set; } = string.Empty;
    }
}
