using NUnit.Framework;
using Shuttle.Access.Events.Client.v1;

namespace Shuttle.Access.Tests;

[TestFixture]
public class ClientFixture
{
    private static readonly byte[] SecretHash = [1, 2, 3];

    private const string Jwks = """{"keys":[{"kty":"RSA","kid":"key-1","n":"sXch","e":"AQAB"}]}""";

    private static Client GetClient(ClientType clientType = ClientType.Confidential, ClientApplicationType applicationType = ClientApplicationType.Web)
    {
        var client = new Client();

        client.Register("client-id", "Client", clientType, applicationType, ClientConsentType.Implicit);

        return client;
    }

    private static ClientConfiguration GetConfiguration(Action<ClientConfiguration>? configure = null)
    {
        var configuration = new ClientConfiguration
        {
            DisplayName = "Client",
            GrantTypes = [ClientGrantTypes.AuthorizationCode, ClientGrantTypes.RefreshToken],
            Scopes = ["openid", "profile"]
        };

        configure?.Invoke(configuration);

        return configuration;
    }

    [Test]
    public void Should_register_an_active_client()
    {
        var client = GetClient();

        Assert.That(client.ClientId, Is.EqualTo("client-id"));
        Assert.That(client.Status, Is.EqualTo(ClientStatus.Active));
    }

    [TestCase("")]
    [TestCase("has space")]
    [TestCase("has/slash")]
    public void Should_not_register_an_invalid_client_id(string clientId)
    {
        Assert.That(() => new Client().Register(clientId, "Client", ClientType.Public, ClientApplicationType.Web, ClientConsentType.Implicit), Throws.TypeOf<DomainException>());
    }

    [Test]
    public void Should_return_only_the_events_for_what_changed()
    {
        var client = GetClient(ClientType.Public);

        var events = client.Configure(GetConfiguration()).ToList();

        Assert.That(events.OfType<GrantTypeAdded>().Count(), Is.EqualTo(2));
        Assert.That(events.OfType<ScopeAdded>().Count(), Is.EqualTo(2));
        Assert.That(events.OfType<DisplayNameSet>(), Is.Empty);

        Assert.That(client.Configure(GetConfiguration()), Is.Empty);

        events = client.Configure(GetConfiguration(configuration =>
        {
            configuration.DisplayName = "Renamed";
            configuration.Scopes = ["openid"];
        })).ToList();

        Assert.That(events.OfType<DisplayNameSet>().Count(), Is.EqualTo(1));
        Assert.That(events.OfType<ScopeRemoved>().Single().Scope, Is.EqualTo("profile"));
    }

    [Test]
    public void Should_be_able_to_add_and_remove_redirect_uris()
    {
        var client = GetClient(ClientType.Public);

        Assert.That(client.AddRedirectUri(" https://app.example.com/callback ", false).Uri, Is.EqualTo("https://app.example.com/callback"));
        Assert.That(client.AddPostLogoutRedirectUri("https://app.example.com/", false).Uri, Is.EqualTo("https://app.example.com/"));
        Assert.That(client.ContainsRedirectUri("https://app.example.com/callback"), Is.True);
        Assert.That(client.ContainsPostLogoutRedirectUri("https://app.example.com/callback"), Is.False);

        Assert.That(() => client.AddRedirectUri("https://app.example.com/callback", false), Throws.TypeOf<DomainException>());

        client.RemoveRedirectUri("https://app.example.com/callback");
        client.RemovePostLogoutRedirectUri("https://app.example.com/");

        Assert.That(client.RedirectUris, Is.Empty);
        Assert.That(client.PostLogoutRedirectUris, Is.Empty);
        Assert.That(() => client.RemoveRedirectUri("https://app.example.com/callback"), Throws.TypeOf<DomainException>());
    }

    [TestCase("app.example.com/callback")]
    [TestCase("https://app.example.com/callback#fragment")]
    [TestCase("https://*.example.com/callback")]
    [TestCase("https://user:password@app.example.com/callback")]
    [TestCase("http://app.example.com/callback")]
    [TestCase("com.example.app:/callback")]
    public void Should_reject_an_invalid_web_redirect_uri(string uri)
    {
        Assert.That(Client.GetRedirectUriError(uri, ClientApplicationType.Web, false), Is.Not.Null);
        Assert.That(() => GetClient(ClientType.Public).AddRedirectUri(uri, false), Throws.TypeOf<DomainException>());
        Assert.That(() => GetClient(ClientType.Public).AddPostLogoutRedirectUri(uri, false), Throws.TypeOf<DomainException>());
    }

    [TestCase("https://app.example.com/callback")]
    [TestCase("http://127.0.0.1:5173/callback")]
    [TestCase("http://[::1]/callback")]
    [TestCase("com.example.app:/callback")]
    public void Should_accept_a_valid_native_redirect_uri(string uri)
    {
        Assert.That(Client.GetRedirectUriError(uri, ClientApplicationType.Native, false), Is.Null);
    }

    [TestCase("http://localhost/callback")]
    [TestCase("http://app.example.com/callback")]
    [TestCase("javascript:alert(1)")]
    [TestCase("file:///etc/passwd")]
    public void Should_reject_an_invalid_native_redirect_uri(string uri)
    {
        Assert.That(Client.GetRedirectUriError(uri, ClientApplicationType.Native, false), Is.Not.Null);
    }

    [Test]
    public void Should_accept_http_redirect_uris_only_when_allowed()
    {
        Assert.That(Client.GetRedirectUriError("http://localhost:5173/callback", ClientApplicationType.Web, false), Is.Not.Null);
        Assert.That(Client.GetRedirectUriError("http://localhost:5173/callback", ClientApplicationType.Web, true), Is.Null);
    }

    [Test]
    public void Should_not_allow_a_public_client_any_credentials_or_the_client_credentials_grant()
    {
        var client = GetClient(ClientType.Public);

        Assert.That(() => client.SetSecret(SecretHash, DateTimeOffset.UtcNow, null), Throws.TypeOf<DomainException>());
        Assert.That(() => client.Configure(GetConfiguration(configuration => configuration.JsonWebKeySet = Jwks)).ToList(), Throws.TypeOf<DomainException>());
        Assert.That(() => client.Configure(GetConfiguration(configuration =>
        {
            configuration.IdentityId = Guid.NewGuid();
            configuration.GrantTypes = [ClientGrantTypes.ClientCredentials];
        })).ToList(), Throws.TypeOf<DomainException>());
    }

    [Test]
    public void Should_require_an_identity_for_the_client_credentials_grant()
    {
        var client = GetClient();

        var configuration = GetConfiguration(item =>
        {
            item.GrantTypes = [ClientGrantTypes.ClientCredentials];
        });

        Assert.That(() => client.Configure(configuration).ToList(), Throws.TypeOf<DomainException>());

        configuration.IdentityId = Guid.NewGuid();

        Assert.That(client.Configure(configuration).OfType<IdentitySet>().Count(), Is.EqualTo(1));
    }

    [Test]
    public void Should_require_the_authorization_code_grant_for_the_refresh_token_grant()
    {
        Assert.That(() => GetClient(ClientType.Public).Configure(GetConfiguration(configuration => configuration.GrantTypes = [ClientGrantTypes.RefreshToken])).ToList(), Throws.TypeOf<DomainException>());
    }

    [TestCase("""{"keys":[]}""")]
    [TestCase("""{"kty":"RSA"}""")]
    [TestCase("""not json""")]
    [TestCase("""{"keys":[{"kty":"RSA","n":"sXch","e":"AQAB","d":"private"}]}""")]
    [TestCase("""{"keys":[{"kty":"oct","k":"symmetric"}]}""")]
    public void Should_reject_an_invalid_json_web_key_set(string jwks)
    {
        Assert.That(() => GetClient().Configure(GetConfiguration(configuration => configuration.JsonWebKeySet = jwks)).ToList(), Throws.TypeOf<DomainException>());
    }

    [Test]
    public void Should_accept_a_json_web_key_set_for_a_confidential_client()
    {
        var client = GetClient();

        _ = client.Configure(GetConfiguration(configuration => configuration.JsonWebKeySet = Jwks)).ToList();

        Assert.That(client.HasJsonWebKeySet, Is.True);
    }

    [Test]
    public void Should_be_able_to_deactivate_and_activate_a_client_that_is_not_fully_configured()
    {
        var client = GetClient();

        client.Deactivate();

        Assert.That(client.Status, Is.EqualTo(ClientStatus.Deactivated));
        Assert.That(client.Activate(), Is.Not.Null);
        Assert.That(client.Status, Is.EqualTo(ClientStatus.Active));
        Assert.That(() => client.Activate(), Throws.TypeOf<DomainException>());
    }

    [Test]
    public void Should_reject_a_secret_that_has_already_expired()
    {
        var now = DateTimeOffset.UtcNow;

        Assert.That(() => GetClient().SetSecret(SecretHash, now, now), Throws.TypeOf<DomainException>());
        Assert.That(GetClient().SetSecret(SecretHash, now, now.AddDays(90)).ExpiresAt, Is.EqualTo(now.AddDays(90)));
    }

    [Test]
    public void Should_not_change_a_removed_client()
    {
        var client = GetClient(ClientType.Public);

        client.Remove();

        Assert.That(() => client.Configure(GetConfiguration()).ToList(), Throws.TypeOf<DomainException>());
        Assert.That(() => client.AddRedirectUri("https://app.example.com/callback", false), Throws.TypeOf<DomainException>());
        Assert.That(() => client.Activate(), Throws.TypeOf<DomainException>());
        Assert.That(() => client.Remove(), Throws.TypeOf<DomainException>());
    }

    [Test]
    public void Should_reject_unsupported_grant_types_and_invalid_scopes()
    {
        Assert.That(() => GetClient(ClientType.Public).Configure(GetConfiguration(configuration => configuration.GrantTypes = ["password"])).ToList(), Throws.TypeOf<DomainException>());
        Assert.That(() => GetClient(ClientType.Public).Configure(GetConfiguration(configuration => configuration.Scopes = ["has\"quote"])).ToList(), Throws.TypeOf<DomainException>());
    }
}
