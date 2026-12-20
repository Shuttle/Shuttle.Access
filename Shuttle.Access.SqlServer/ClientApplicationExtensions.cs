using System.Text.Json;
using OpenIddict.EntityFrameworkCore.Models;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Shuttle.Access.SqlServer;

/// <summary>
///     Maps a projected <see cref="Models.Client" /> onto the OpenIddict application (`access.ClientApplication`) that the
///     authorization server reads.  The event store remains the source of truth: the application row is a projection.
/// </summary>
public static class ClientApplicationExtensions
{
    /// <summary>
    ///     The application property holding when the client secret expires (ISO 8601), if it does.
    /// </summary>
    public const string SecretExpiresAtProperty = "secret_expires_at";

    extension(Models.Client client)
    {
        public void ApplyTo(OpenIddictEntityFrameworkCoreApplication<Guid> application)
        {
            ArgumentNullException.ThrowIfNull(client);
            ArgumentNullException.ThrowIfNull(application);

            var confidential = client.ClientType == (int)ClientType.Confidential;

            application.Id = client.Id;
            application.ClientId = client.ClientId;
            application.DisplayName = client.DisplayName;
            application.ClientType = confidential ? ClientTypes.Confidential : ClientTypes.Public;
            application.ApplicationType = client.ApplicationType == (int)ClientApplicationType.Native ? ApplicationTypes.Native : ApplicationTypes.Web;
            application.ConsentType = client.ConsentType == (int)ClientConsentType.Explicit ? ConsentTypes.Explicit : ConsentTypes.Implicit;

            // the hash is written verbatim: secrets are verified with `IHashingService.VerifyPassword` by the
            // authorization server's application manager, never hashed again by OpenIddict
            application.ClientSecret = confidential && client.SecretHash is { Length: > 0 } ? Convert.ToBase64String(client.SecretHash) : null;
            application.JsonWebKeySet = confidential && !string.IsNullOrWhiteSpace(client.JsonWebKeySet) ? client.JsonWebKeySet : null;
            application.RedirectUris = Serialize(client.RedirectUris);
            application.PostLogoutRedirectUris = Serialize(client.PostLogoutRedirectUris);
            application.Permissions = Serialize(client.GetPermissions());
            // a public client always has to use PKCE; the authorization server requires it of confidential clients as
            // well unless `RequirePkceForConfidentialClients` is switched off
            application.Requirements = Serialize(!confidential && client.GrantTypes.Contains(ClientGrantTypes.AuthorizationCode) ? [Requirements.Features.ProofKeyForCodeExchange] : []);
            application.Properties = client.SecretExpiresAt.HasValue
                ? JsonSerializer.Serialize(new Dictionary<string, string> { [SecretExpiresAtProperty] = client.SecretExpiresAt.Value.ToString("O") })
                : null;
            application.ConcurrencyToken = Guid.NewGuid().ToString();
        }

        /// <summary>
        ///     The OpenIddict permissions of the client: none unless it is active, so that a deactivated client is refused
        ///     by every endpoint.
        /// </summary>
        public List<string> GetPermissions()
        {
            ArgumentNullException.ThrowIfNull(client);

            var result = new List<string>();

            if (client.Status != (int)ClientStatus.Active || client.GrantTypes.Count == 0)
            {
                return result;
            }

            result.Add(Permissions.Endpoints.Token);
            result.Add(Permissions.Endpoints.Revocation);

            if (client.ClientType == (int)ClientType.Confidential)
            {
                result.Add(Permissions.Endpoints.Introspection);
            }

            if (client.GrantTypes.Contains(ClientGrantTypes.AuthorizationCode))
            {
                result.Add(Permissions.Endpoints.Authorization);
                result.Add(Permissions.Endpoints.EndSession);
                result.Add(Permissions.GrantTypes.AuthorizationCode);
                result.Add(Permissions.ResponseTypes.Code);
            }

            if (client.GrantTypes.Contains(ClientGrantTypes.RefreshToken))
            {
                result.Add(Permissions.GrantTypes.RefreshToken);
            }

            if (client.GrantTypes.Contains(ClientGrantTypes.ClientCredentials))
            {
                result.Add(Permissions.GrantTypes.ClientCredentials);
            }

            result.AddRange(client.Scopes.Select(scope => Permissions.Prefixes.Scope + scope));

            return result;
        }
    }

    private static string? Serialize(List<string> values)
    {
        return values.Count == 0 ? null : JsonSerializer.Serialize(values);
    }
}
