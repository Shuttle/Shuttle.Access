using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Shuttle.Access.Events.Client.v1;
using Shuttle.Contract;

namespace Shuttle.Access;

public enum ClientType
{
    Public = 1,
    Confidential = 2
}

public enum ClientApplicationType
{
    Web = 1,
    Native = 2
}

public enum ClientConsentType
{
    Implicit = 1,
    Explicit = 2
}

public enum ClientStatus
{
    Active = 1,
    Deactivated = 2,
    Removed = 3
}

/// <summary>
///     An OAuth2 / OpenID Connect client (relying party or service).  A client is active once it is registered: a client
///     that is not yet fully configured (e.g. no grant type, redirect URI or credential) is simply refused by the
///     requests that need what is missing.
/// </summary>
public partial class Client
{
    public const int DisplayNameMaximumLength = 200;
    public const int ScopeMaximumLength = 200;

    private static readonly string[] DisallowedSchemes = ["javascript", "data", "file", "vbscript", "about", "blob", "ftp", "ws", "wss"];
    private static readonly string[] PrivateJsonWebKeyMembers = ["d", "p", "q", "dp", "dq", "qi", "oth", "k"];

    private readonly List<string> _grantTypes = [];
    private readonly List<string> _postLogoutRedirectUris = [];
    private readonly List<string> _redirectUris = [];
    private readonly List<string> _scopes = [];

    public ClientApplicationType ApplicationType { get; private set; }
    public string ClientId { get; private set; } = string.Empty;
    public ClientType ClientType { get; private set; }
    public ClientConsentType ConsentType { get; private set; }
    public string DisplayName { get; private set; } = string.Empty;
    public IReadOnlyList<string> GrantTypes => _grantTypes.AsReadOnly();
    public bool HasJsonWebKeySet => !string.IsNullOrWhiteSpace(JsonWebKeySet);
    public bool HasSecret => SecretHash.Length > 0;
    public Guid? IdentityId { get; private set; }
    public string JsonWebKeySet { get; private set; } = string.Empty;
    public IReadOnlyList<string> PostLogoutRedirectUris => _postLogoutRedirectUris.AsReadOnly();
    public IReadOnlyList<string> RedirectUris => _redirectUris.AsReadOnly();
    public IReadOnlyList<string> Scopes => _scopes.AsReadOnly();
    public byte[] SecretHash { get; private set; } = [];
    public DateTimeOffset? SecretExpiresAt { get; private set; }
    public ClientStatus Status { get; private set; }

    public Activated Activate()
    {
        GuardAgainstRemoved();

        if (Status == ClientStatus.Active)
        {
            throw new DomainException(string.Format(Resources.ClientStatusInvalid, ClientId, ClientStatus.Active));
        }

        return On(new Activated());
    }

    /// <summary>
    ///     Applies the given configuration and returns the events for whatever changed: nothing is returned when the
    ///     configuration is unchanged.
    /// </summary>
    /// <param name="configuration">The complete configuration that the client should have.</param>
    public IEnumerable<object> Configure(ClientConfiguration configuration)
    {
        Guard.AgainstNull(configuration);

        GuardAgainstRemoved();

        var normalized = Normalize(configuration);

        GuardAgainstInvalidConfiguration(GetConfigurationErrors(ClientType, normalized, HasSecret));

        var result = new List<object>();

        if (!DisplayName.Equals(normalized.DisplayName, StringComparison.Ordinal))
        {
            result.Add(On(new DisplayNameSet { DisplayName = normalized.DisplayName }));
        }

        if (IdentityId != normalized.IdentityId)
        {
            result.Add(On(new IdentitySet { IdentityId = normalized.IdentityId }));
        }

        result.AddRange(_grantTypes.Except(normalized.GrantTypes, StringComparer.Ordinal).ToList().Select(grantType => On(new GrantTypeRemoved { GrantType = grantType })));
        result.AddRange(normalized.GrantTypes.Except(_grantTypes, StringComparer.Ordinal).ToList().Select(grantType => On(new GrantTypeAdded { GrantType = grantType })));
        result.AddRange(_scopes.Except(normalized.Scopes, StringComparer.Ordinal).ToList().Select(scope => On(new ScopeRemoved { Scope = scope })));
        result.AddRange(normalized.Scopes.Except(_scopes, StringComparer.Ordinal).ToList().Select(scope => On(new ScopeAdded { Scope = scope })));

        if (!JsonWebKeySet.Equals(normalized.JsonWebKeySet, StringComparison.Ordinal))
        {
            result.Add(On(new JsonWebKeySetSet { JsonWebKeySet = normalized.JsonWebKeySet }));
        }

        return result;
    }

    /// <summary>
    ///     Adds a post-logout redirect URI.
    /// </summary>
    /// <param name="uri">The absolute URI, which must match exactly when it is requested.</param>
    /// <param name="allowHttp">
    ///     Whether `http` URIs are accepted, which should only be the case in development.  Loopback IP addresses are
    ///     always accepted for native clients (RFC 8252).
    /// </param>
    public PostLogoutRedirectUriAdded AddPostLogoutRedirectUri(string uri, bool allowHttp)
    {
        var value = GuardAgainstInvalidRedirectUri(uri, _postLogoutRedirectUris, allowHttp);

        return On(new PostLogoutRedirectUriAdded { Uri = value });
    }

    /// <summary>
    ///     Adds a redirect URI.
    /// </summary>
    /// <param name="uri">The absolute URI, which must match exactly when it is requested.</param>
    /// <param name="allowHttp">
    ///     Whether `http` URIs are accepted, which should only be the case in development.  Loopback IP addresses are
    ///     always accepted for native clients (RFC 8252).
    /// </param>
    public RedirectUriAdded AddRedirectUri(string uri, bool allowHttp)
    {
        var value = GuardAgainstInvalidRedirectUri(uri, _redirectUris, allowHttp);

        return On(new RedirectUriAdded { Uri = value });
    }

    public bool ContainsPostLogoutRedirectUri(string uri)
    {
        return _postLogoutRedirectUris.Contains((uri ?? string.Empty).Trim(), StringComparer.Ordinal);
    }

    public bool ContainsRedirectUri(string uri)
    {
        return _redirectUris.Contains((uri ?? string.Empty).Trim(), StringComparer.Ordinal);
    }

    public Deactivated Deactivate()
    {
        GuardAgainstRemoved();

        return Status == ClientStatus.Deactivated
            ? throw new DomainException(string.Format(Resources.ClientStatusInvalid, ClientId, ClientStatus.Deactivated))
            : On(new Deactivated());
    }

    public ClientConfiguration GetConfiguration()
    {
        return new()
        {
            DisplayName = DisplayName,
            IdentityId = IdentityId,
            GrantTypes = [.. _grantTypes],
            Scopes = [.. _scopes],
            JsonWebKeySet = JsonWebKeySet
        };
    }

    /// <summary>
    ///     Returns every rule that the given configuration breaks, or an empty list when it is valid.  This is the same
    ///     check that <see cref="Configure" /> applies, made available so that callers can validate a request before it is
    ///     dispatched.  Completeness (e.g. a grant type, redirect URI or credential) is not checked: a client that lacks
    ///     what a request needs is refused by that request.
    /// </summary>
    /// <param name="clientType">The client type, which is fixed at registration.</param>
    /// <param name="configuration">The configuration to check.</param>
    /// <param name="hasSecret">Whether the client has a secret.</param>
    public static IReadOnlyList<string> GetConfigurationErrors(ClientType clientType, ClientConfiguration configuration, bool hasSecret)
    {
        Guard.AgainstNull(configuration);

        var normalized = Normalize(configuration);
        var result = new List<string>();

        if (string.IsNullOrWhiteSpace(normalized.DisplayName) || normalized.DisplayName.Length > DisplayNameMaximumLength)
        {
            result.Add(Resources.ClientDisplayNameRequired);
        }

        result.AddRange(normalized.GrantTypes
            .Where(grantType => !ClientGrantTypes.All.Contains(grantType, StringComparer.Ordinal))
            .Select(grantType => string.Format(Resources.ClientGrantTypeNotSupported, grantType)));

        result.AddRange(normalized.Scopes
            .Where(scope => !IsValidScope(scope))
            .Select(scope => string.Format(Resources.ClientScopeInvalid, scope)));

        var hasJsonWebKeySet = !string.IsNullOrWhiteSpace(normalized.JsonWebKeySet);

        if (hasJsonWebKeySet && !IsValidJsonWebKeySet(normalized.JsonWebKeySet))
        {
            result.Add(Resources.ClientJsonWebKeySetInvalid);
        }

        if (clientType == ClientType.Public)
        {
            if (hasSecret || hasJsonWebKeySet)
            {
                result.Add(Resources.ClientPublicCredentialNotAllowed);
            }

            if (normalized.GrantTypes.Contains(ClientGrantTypes.ClientCredentials))
            {
                result.Add(Resources.ClientPublicClientCredentialsNotAllowed);
            }
        }

        if (normalized.GrantTypes.Contains(ClientGrantTypes.ClientCredentials) && !normalized.IdentityId.HasValue)
        {
            result.Add(Resources.ClientIdentityRequired);
        }

        if (normalized.GrantTypes.Contains(ClientGrantTypes.RefreshToken) && !normalized.GrantTypes.Contains(ClientGrantTypes.AuthorizationCode))
        {
            result.Add(Resources.ClientRefreshTokenRequiresAuthorizationCode);
        }

        return result;
    }

    /// <summary>
    ///     Returns the reason the given redirect (or post-logout redirect) URI is not acceptable, or <c>null</c> when it is.
    /// </summary>
    public static string? GetRedirectUriError(string uri, ClientApplicationType applicationType, bool allowHttp)
    {
        if (string.IsNullOrWhiteSpace(uri) ||
            uri.Contains('*') ||
            uri.Contains('#') ||
            !Uri.TryCreate(uri, UriKind.Absolute, out var parsed) ||
            !string.IsNullOrEmpty(parsed.Fragment) ||
            !string.IsNullOrEmpty(parsed.UserInfo))
        {
            return string.Format(Resources.ClientRedirectUriInvalid, uri);
        }

        var scheme = parsed.Scheme.ToLowerInvariant();

        if (scheme == Uri.UriSchemeHttps)
        {
            return null;
        }

        if (scheme == Uri.UriSchemeHttp)
        {
            if (allowHttp || applicationType == ClientApplicationType.Native && IsLoopbackIpAddress(parsed))
            {
                return null;
            }
        }
        else if (applicationType == ClientApplicationType.Native && !DisallowedSchemes.Contains(scheme))
        {
            // private-use URI scheme (RFC 8252 §7.1)
            return null;
        }

        return string.Format(applicationType == ClientApplicationType.Web
            ? Resources.ClientWebRedirectUriSchemeNotAllowed
            : Resources.ClientNativeRedirectUriSchemeNotAllowed, uri);
    }

    private void GuardAgainstInvalidConfiguration(IReadOnlyList<string> errors)
    {
        if (errors.Count > 0)
        {
            throw new DomainException(string.Format(Resources.ClientConfigurationException, ClientId, string.Join(" ", errors)));
        }
    }

    private string GuardAgainstInvalidRedirectUri(string uri, List<string> existing, bool allowHttp)
    {
        GuardAgainstRemoved();

        var value = (uri ?? string.Empty).Trim();
        var error = GetRedirectUriError(value, ApplicationType, allowHttp);

        if (error != null)
        {
            throw new DomainException(string.Format(Resources.ClientConfigurationException, ClientId, error));
        }

        if (existing.Contains(value, StringComparer.Ordinal))
        {
            throw new DomainException(string.Format(Resources.ClientRedirectUriExistsException, ClientId, value));
        }

        return value;
    }

    private void GuardAgainstRemoved()
    {
        if (Status == ClientStatus.Removed)
        {
            throw new DomainException(string.Format(Resources.ClientRemovedException, ClientId));
        }
    }

    private static bool IsLoopbackIpAddress(Uri uri)
    {
        return uri.HostNameType is UriHostNameType.IPv4 or UriHostNameType.IPv6 &&
               IPAddress.TryParse(uri.DnsSafeHost, out var address) &&
               IPAddress.IsLoopback(address);
    }

    public static bool IsValidClientId(string clientId)
    {
        return !string.IsNullOrEmpty(clientId) && ClientIdRegex().IsMatch(clientId);
    }

    private static bool IsValidJsonWebKeySet(string jsonWebKeySet)
    {
        try
        {
            using var document = JsonDocument.Parse(jsonWebKeySet);

            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("keys", out var keys) ||
                keys.ValueKind != JsonValueKind.Array ||
                keys.GetArrayLength() == 0)
            {
                return false;
            }

            foreach (var key in keys.EnumerateArray())
            {
                if (key.ValueKind != JsonValueKind.Object ||
                    !key.TryGetProperty("kty", out var kty) ||
                    kty.ValueKind != JsonValueKind.String ||
                    PrivateJsonWebKeyMembers.Any(member => key.TryGetProperty(member, out _)))
                {
                    return false;
                }
            }

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool IsValidScope(string scope)
    {
        return scope.Length <= ScopeMaximumLength && ScopeRegex().IsMatch(scope);
    }

    public static string Key(string clientId)
    {
        return $"[client]:client-id={clientId}";
    }

    private static ClientConfiguration Normalize(ClientConfiguration configuration)
    {
        return new()
        {
            DisplayName = (configuration.DisplayName ?? string.Empty).Trim(),
            IdentityId = configuration.IdentityId == Guid.Empty ? null : configuration.IdentityId,
            GrantTypes = Values(configuration.GrantTypes),
            Scopes = Values(configuration.Scopes),
            JsonWebKeySet = (configuration.JsonWebKeySet ?? string.Empty).Trim()
        };

        static List<string> Values(IEnumerable<string>? values)
        {
            return (values ?? [])
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToList();
        }
    }

    private Registered On(Registered registered)
    {
        Guard.AgainstNull(registered);

        ClientId = registered.ClientId;
        DisplayName = registered.DisplayName;
        ClientType = registered.ClientType;
        ApplicationType = registered.ApplicationType;
        ConsentType = registered.ConsentType;
        Status = ClientStatus.Active;

        return registered;
    }

    private DisplayNameSet On(DisplayNameSet displayNameSet)
    {
        DisplayName = Guard.AgainstNull(displayNameSet).DisplayName;

        return displayNameSet;
    }

    private IdentitySet On(IdentitySet identitySet)
    {
        IdentityId = Guard.AgainstNull(identitySet).IdentityId;

        return identitySet;
    }

    private RedirectUriAdded On(RedirectUriAdded redirectUriAdded)
    {
        _redirectUris.Add(Guard.AgainstNull(redirectUriAdded).Uri);

        return redirectUriAdded;
    }

    private RedirectUriRemoved On(RedirectUriRemoved redirectUriRemoved)
    {
        _redirectUris.Remove(Guard.AgainstNull(redirectUriRemoved).Uri);

        return redirectUriRemoved;
    }

    private PostLogoutRedirectUriAdded On(PostLogoutRedirectUriAdded postLogoutRedirectUriAdded)
    {
        _postLogoutRedirectUris.Add(Guard.AgainstNull(postLogoutRedirectUriAdded).Uri);

        return postLogoutRedirectUriAdded;
    }

    private PostLogoutRedirectUriRemoved On(PostLogoutRedirectUriRemoved postLogoutRedirectUriRemoved)
    {
        _postLogoutRedirectUris.Remove(Guard.AgainstNull(postLogoutRedirectUriRemoved).Uri);

        return postLogoutRedirectUriRemoved;
    }

    private GrantTypeAdded On(GrantTypeAdded grantTypeAdded)
    {
        _grantTypes.Add(Guard.AgainstNull(grantTypeAdded).GrantType);

        return grantTypeAdded;
    }

    private GrantTypeRemoved On(GrantTypeRemoved grantTypeRemoved)
    {
        _grantTypes.Remove(Guard.AgainstNull(grantTypeRemoved).GrantType);

        return grantTypeRemoved;
    }

    private ScopeAdded On(ScopeAdded scopeAdded)
    {
        _scopes.Add(Guard.AgainstNull(scopeAdded).Scope);

        return scopeAdded;
    }

    private ScopeRemoved On(ScopeRemoved scopeRemoved)
    {
        _scopes.Remove(Guard.AgainstNull(scopeRemoved).Scope);

        return scopeRemoved;
    }

    private SecretSet On(SecretSet secretSet)
    {
        Guard.AgainstNull(secretSet);

        SecretHash = secretSet.SecretHash;
        SecretExpiresAt = secretSet.ExpiresAt;

        return secretSet;
    }

    private JsonWebKeySetSet On(JsonWebKeySetSet jsonWebKeySetSet)
    {
        JsonWebKeySet = Guard.AgainstNull(jsonWebKeySetSet).JsonWebKeySet;

        return jsonWebKeySetSet;
    }

    private Activated On(Activated activated)
    {
        Guard.AgainstNull(activated);

        Status = ClientStatus.Active;

        return activated;
    }

    private Deactivated On(Deactivated deactivated)
    {
        Guard.AgainstNull(deactivated);

        Status = ClientStatus.Deactivated;

        return deactivated;
    }

    private Removed On(Removed removed)
    {
        Guard.AgainstNull(removed);

        Status = ClientStatus.Removed;

        return removed;
    }

    public Registered Register(string clientId, string displayName, ClientType clientType, ClientApplicationType applicationType, ClientConsentType consentType)
    {
        if (!IsValidClientId(clientId))
        {
            throw new DomainException(string.Format(Resources.ClientIdInvalidException, clientId));
        }

        if (string.IsNullOrWhiteSpace(displayName) || displayName.Trim().Length > DisplayNameMaximumLength)
        {
            throw new DomainException(Resources.ClientDisplayNameRequired);
        }

        return On(new Registered
        {
            ClientId = clientId,
            DisplayName = displayName.Trim(),
            ClientType = Guard.AgainstUndefinedEnum<ClientType>(clientType),
            ApplicationType = Guard.AgainstUndefinedEnum<ClientApplicationType>(applicationType),
            ConsentType = Guard.AgainstUndefinedEnum<ClientConsentType>(consentType)
        });
    }

    public Removed Remove()
    {
        GuardAgainstRemoved();

        return On(new Removed { ClientId = ClientId });
    }

    public PostLogoutRedirectUriRemoved RemovePostLogoutRedirectUri(string uri)
    {
        GuardAgainstRemoved();

        var value = (uri ?? string.Empty).Trim();

        return !_postLogoutRedirectUris.Contains(value, StringComparer.Ordinal)
            ? throw new DomainException(string.Format(Resources.ClientRedirectUriNotFoundException, ClientId, value))
            : On(new PostLogoutRedirectUriRemoved { Uri = value });
    }

    public RedirectUriRemoved RemoveRedirectUri(string uri)
    {
        GuardAgainstRemoved();

        var value = (uri ?? string.Empty).Trim();

        return !_redirectUris.Contains(value, StringComparer.Ordinal)
            ? throw new DomainException(string.Format(Resources.ClientRedirectUriNotFoundException, ClientId, value))
            : On(new RedirectUriRemoved { Uri = value });
    }

    /// <summary>
    ///     Sets the client secret.  Only the hash is kept: the plaintext secret is shown to the caller once and never
    ///     stored.
    /// </summary>
    /// <param name="secretHash">The secret hashed with <see cref="IHashingService.HashPassword" />.</param>
    /// <param name="setAt">When the secret is set.</param>
    /// <param name="expiresAt">When the secret expires, if ever.</param>
    public SecretSet SetSecret(byte[] secretHash, DateTimeOffset setAt, DateTimeOffset? expiresAt)
    {
        Guard.AgainstEmpty(secretHash);

        GuardAgainstRemoved();

        if (ClientType == ClientType.Public)
        {
            throw new DomainException(string.Format(Resources.ClientConfigurationException, ClientId, Resources.ClientPublicCredentialNotAllowed));
        }

        if (expiresAt.HasValue && expiresAt.Value <= setAt)
        {
            throw new DomainException(Resources.ClientSecretExpiresAtInvalid);
        }

        return On(new SecretSet
        {
            SecretHash = secretHash,
            SetAt = setAt,
            ExpiresAt = expiresAt
        });
    }

    [GeneratedRegex("^[A-Za-z0-9._~-]{1,100}$")]
    private static partial Regex ClientIdRegex();

    [GeneratedRegex(@"^[\x21\x23-\x5B\x5D-\x7E]+$")]
    private static partial Regex ScopeRegex();
}
