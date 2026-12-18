namespace Shuttle.Access.Query;

public class Client
{
    public ClientApplicationType ApplicationType { get; set; }
    public string ClientId { get; set; } = string.Empty;
    public ClientType ClientType { get; set; }
    public ClientConsentType ConsentType { get; set; }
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
    public ClientStatus Status { get; set; }

    public class Specification : Specification<Specification>
    {
        private readonly List<string> _clientIds = [];
        private readonly List<ClientStatus> _statuses = [];

        public IEnumerable<string> ClientIds => _clientIds.AsReadOnly();
        public Guid? IdentityId { get; private set; }

        /// <summary>
        ///     Matches part of the client id or the display name.
        /// </summary>
        public string Match { get; private set; } = string.Empty;

        public IEnumerable<ClientStatus> Statuses => _statuses.AsReadOnly();

        public Specification AddClientId(string clientId)
        {
            if (!_clientIds.Contains(clientId))
            {
                _clientIds.Add(clientId);
            }

            return this;
        }

        public Specification AddStatus(ClientStatus status)
        {
            if (!_statuses.Contains(status))
            {
                _statuses.Add(status);
            }

            return this;
        }

        public Specification WithIdentityId(Guid identityId)
        {
            IdentityId = identityId;

            return this;
        }

        public Specification WithMatch(string match)
        {
            Match = match;

            return this;
        }
    }
}
