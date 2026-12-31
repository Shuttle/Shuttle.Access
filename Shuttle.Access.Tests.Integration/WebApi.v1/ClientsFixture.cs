using System.Net;
using Moq;
using NUnit.Framework;
using Shuttle.Access.Messages.v1;

namespace Shuttle.Access.Tests.Integration.WebApi.v1;

public class ClientsFixture
{
    private static Query.Client GetClient(ClientType clientType = ClientType.Confidential)
    {
        return new()
        {
            Id = Guid.NewGuid(),
            ClientId = "service",
            DisplayName = "Service",
            ClientType = clientType,
            ApplicationType = ClientApplicationType.Web,
            ConsentType = ClientConsentType.Implicit,
            IdentityId = Guid.NewGuid(),
            GrantTypes = [ClientGrantTypes.ClientCredentials],
            Status = ClientStatus.Deactivated
        };
    }

    private static void SetupClient(FixtureWebApplicationFactory factory, Query.Client client)
    {
        factory.ClientQuery.Setup(m => m.SearchAsync(It.IsAny<Query.Client.Specification>(), It.IsAny<CancellationToken>())).ReturnsAsync([client]);
    }

    [Test]
    public async Task Should_register_a_confidential_client_and_return_its_generated_secret_once_async()
    {
        var factory = new FixtureWebApplicationFactory();

        factory.IdentityQuery.Setup(m => m.CountAsync(It.IsAny<Query.Identity.Specification>(), It.IsAny<CancellationToken>())).ReturnsAsync(1);

        RegisterClient? sent = null;

        factory.Bus.Setup(m => m.SendAsync(It.IsAny<RegisterClient>(), null, It.IsAny<CancellationToken>()))
            .Callback<object, Action<Hopper.TransportMessageBuilder>?, CancellationToken>((message, _, _) => sent = (RegisterClient)message);

        var response = await factory.GetAccessClient().Clients.RegisterAsync(new()
        {
            ClientId = "service",
            DisplayName = "Service",
            ClientType = (int)ClientType.Confidential,
            IdentityId = Guid.NewGuid(),
            GrantTypes = [ClientGrantTypes.ClientCredentials],
            GenerateSecret = true
        });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
        Assert.That(response.Content, Is.Not.Null);
        Assert.That(response.Content!.Secret, Is.Not.Empty);

        Assert.That(sent, Is.Not.Null);
        Assert.That(sent!.SecretHash, Is.Not.Empty);

        // the plaintext secret never leaves the endpoint other than in the response
        Assert.That(System.Text.Encoding.UTF8.GetString(sent.SecretHash), Does.Not.Contain(response.Content.Secret));
    }

    [Test]
    public async Task Should_not_register_a_client_that_breaks_the_client_rules_async()
    {
        var factory = new FixtureWebApplicationFactory();

        var response = await factory.GetAccessClient().Clients.RegisterAsync(new()
        {
            ClientId = "portal",
            DisplayName = "Portal",
            ClientType = (int)ClientType.Public,
            GrantTypes = [ClientGrantTypes.AuthorizationCode],
            JsonWebKeySet = """{"keys":[{"kty":"RSA","n":"sXch","e":"AQAB"}]}"""
        });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        factory.Bus.Verify(m => m.SendAsync(It.IsAny<object>(), null, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Should_not_register_a_client_id_that_is_in_use_async()
    {
        var factory = new FixtureWebApplicationFactory();

        SetupClient(factory, GetClient());

        var response = await factory.GetAccessClient().Clients.RegisterAsync(new()
        {
            ClientId = "service",
            DisplayName = "Service"
        });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
    }

    [Test]
    public async Task Should_not_manage_clients_outside_the_system_tenant_async()
    {
        var factory = new FixtureWebApplicationFactory(tenantId: Guid.NewGuid());

        var client = factory.GetAccessClient().Clients;

        Assert.That((await client.RegisterAsync(new() { ClientId = "service", DisplayName = "Service" })).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await client.SearchAsync(new())).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await client.DeleteAsync(Guid.NewGuid())).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        factory.Bus.Verify(m => m.SendAsync(It.IsAny<object>(), null, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Should_generate_a_new_secret_for_a_confidential_client_only_async()
    {
        var factory = new FixtureWebApplicationFactory();
        var client = GetClient();

        SetupClient(factory, client);

        var response = await factory.GetAccessClient().Clients.SetSecretAsync(client.Id, new());

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content!.Secret, Is.Not.Empty);

        factory.Bus.Verify(m => m.SendAsync(It.Is<SetClientSecret>(message => message.Id == client.Id && message.SecretHash.Length > 0), null, It.IsAny<CancellationToken>()), Times.Once);

        var publicFactory = new FixtureWebApplicationFactory();

        SetupClient(publicFactory, GetClient(ClientType.Public));

        Assert.That((await publicFactory.GetAccessClient().Clients.SetSecretAsync(client.Id, new())).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Should_activate_a_client_that_is_not_fully_configured_async()
    {
        var factory = new FixtureWebApplicationFactory();
        var client = GetClient();

        SetupClient(factory, client);

        // confidential, without a secret or a JSON Web Key Set
        Assert.That((await factory.GetAccessClient().Clients.SetStatusAsync(client.Id, new() { Status = (int)ClientStatus.Active })).StatusCode, Is.EqualTo(HttpStatusCode.Accepted));

        factory.Bus.Verify(m => m.SendAsync(It.Is<SetClientStatus>(message => message.Status == (int)ClientStatus.Active), null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestCase(0)]
    [TestCase((int)ClientStatus.Removed)]
    [TestCase(4)]
    public async Task Should_not_be_able_to_set_an_invalid_client_status_async(int status)
    {
        var factory = new FixtureWebApplicationFactory();
        var client = GetClient();

        SetupClient(factory, client);

        Assert.That((await factory.GetAccessClient().Clients.SetStatusAsync(client.Id, new() { Status = status })).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(factory.Bus.Invocations, Is.Empty);
    }

    [Test]
    public async Task Should_add_and_remove_redirect_uris_async()
    {
        var factory = new FixtureWebApplicationFactory();
        var client = GetClient();

        client.RedirectUris = ["https://app.example.com/callback"];

        SetupClient(factory, client);

        var clients = factory.GetAccessClient().Clients;

        Assert.That((await clients.AddRedirectUriAsync(client.Id, new() { Uri = "https://app.example.com/other" })).StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
        Assert.That((await clients.AddRedirectUriAsync(client.Id, new() { Uri = "https://app.example.com/callback" })).StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That((await clients.AddRedirectUriAsync(client.Id, new() { Uri = "https://app.example.com/callback#fragment" })).StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That((await clients.AddPostLogoutRedirectUriAsync(client.Id, new() { Uri = "https://app.example.com/callback" })).StatusCode, Is.EqualTo(HttpStatusCode.Accepted));

        Assert.That((await clients.RemoveRedirectUriAsync(client.Id, "https://app.example.com/callback")).StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
        Assert.That((await clients.RemovePostLogoutRedirectUriAsync(client.Id, "https://app.example.com/callback")).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        factory.Bus.Verify(m => m.SendAsync(It.Is<AddClientRedirectUri>(message => message.Type == (int)ClientRedirectUriType.SignIn && message.Uri == "https://app.example.com/other"), null, It.IsAny<CancellationToken>()), Times.Once);
        factory.Bus.Verify(m => m.SendAsync(It.Is<AddClientRedirectUri>(message => message.Type == (int)ClientRedirectUriType.PostLogout), null, It.IsAny<CancellationToken>()), Times.Once);
        factory.Bus.Verify(m => m.SendAsync(It.Is<RemoveClientRedirectUri>(message => message.Uri == "https://app.example.com/callback"), null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Should_set_the_configuration_of_a_client_async()
    {
        var factory = new FixtureWebApplicationFactory();
        var client = GetClient();

        SetupClient(factory, client);

        factory.IdentityQuery.Setup(m => m.CountAsync(It.IsAny<Query.Identity.Specification>(), It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var response = await factory.GetAccessClient().Clients.SetConfigurationAsync(client.Id, new()
        {
            DisplayName = "Renamed",
            IdentityId = client.IdentityId,
            GrantTypes = [ClientGrantTypes.ClientCredentials],
            Scopes = ["access"]
        });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));

        factory.Bus.Verify(m => m.SendAsync(It.Is<SetClientConfiguration>(message => message.Configuration.DisplayName == "Renamed"), null, It.IsAny<CancellationToken>()), Times.Once);

        response = await factory.GetAccessClient().Clients.SetConfigurationAsync(client.Id, new()
        {
            DisplayName = "Renamed",
            GrantTypes = [ClientGrantTypes.ClientCredentials]
        });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }
}
