using Microsoft.Extensions.Options;
using Moq;
using NUnit.Framework;
using Shuttle.Access.Application;
using Shuttle.Access.Events.Client.v1;
using Shuttle.Recall.SqlServer.Storage;

namespace Shuttle.Access.Tests.Participants;

[TestFixture]
public class ClientParticipantFixture
{
    private static readonly Guid TenantId = Guid.NewGuid();

    private static RegisterClient GetRegisterClient(Guid id, Action<ClientConfiguration>? configure = null)
    {
        var configuration = new ClientConfiguration
        {
            DisplayName = "Service",
            IdentityId = Guid.NewGuid(),
            GrantTypes = [ClientGrantTypes.ClientCredentials]
        };

        configure?.Invoke(configuration);

        return new(id, "service", ClientType.Confidential, ClientApplicationType.Web, ClientConsentType.Implicit, configuration, TenantId, "test")
        {
            SecretHash = [1, 2, 3]
        };
    }

    [Test]
    public async Task Should_register_a_client_async()
    {
        var eventStore = new FixtureEventStore();
        var idKeyRepository = new Mock<IIdKeyRepository>();
        var id = Guid.NewGuid();

        await new RegisterClientParticipant(Options.Create(new AccessOptions()), eventStore, idKeyRepository.Object).HandleAsync(GetRegisterClient(id));

        Assert.That(eventStore.FindEvent<Registered>(id), Is.Not.Null);
        Assert.That(eventStore.FindEvent<IdentitySet>(id), Is.Not.Null);
        Assert.That(eventStore.FindEvent<GrantTypeAdded>(id), Is.Not.Null);
        Assert.That(eventStore.FindEvent<SecretSet>(id), Is.Not.Null);
        Assert.That(eventStore.FindEvent<Activated>(id), Is.Null);

        idKeyRepository.Verify(m => m.AddAsync(id, Client.Key("service"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Should_not_claim_the_client_id_when_the_registration_is_invalid_async()
    {
        var eventStore = new FixtureEventStore();
        var idKeyRepository = new Mock<IIdKeyRepository>();

        var participant = new RegisterClientParticipant(Options.Create(new AccessOptions()), eventStore, idKeyRepository.Object);

        Assert.That(async () => await participant.HandleAsync(GetRegisterClient(Guid.NewGuid(), configuration => configuration.IdentityId = null)), Throws.TypeOf<DomainException>());

        idKeyRepository.Verify(m => m.AddAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Should_ignore_a_client_id_that_is_already_registered_async()
    {
        var eventStore = new FixtureEventStore();
        var idKeyRepository = new Mock<IIdKeyRepository>();
        var id = Guid.NewGuid();

        idKeyRepository.Setup(m => m.ContainsAsync(Client.Key("service"), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        await new RegisterClientParticipant(Options.Create(new AccessOptions()), eventStore, idKeyRepository.Object).HandleAsync(GetRegisterClient(id));

        Assert.That(eventStore.FindEvent<Registered>(id), Is.Null);
    }

    [Test]
    public async Task Should_set_the_configuration_secret_and_status_of_a_client_async()
    {
        var eventStore = new FixtureEventStore();
        var idKeyRepository = new Mock<IIdKeyRepository>();
        var id = Guid.NewGuid();
        var accessOptions = Options.Create(new AccessOptions());

        await new RegisterClientParticipant(accessOptions, eventStore, idKeyRepository.Object).HandleAsync(GetRegisterClient(id));

        await new SetClientConfigurationParticipant(eventStore).HandleAsync(new(id, new()
        {
            DisplayName = "Renamed",
            IdentityId = Guid.NewGuid(),
            GrantTypes = [ClientGrantTypes.ClientCredentials],
            Scopes = ["access"]
        }, TenantId, "test"));

        Assert.That(eventStore.FindEvent<DisplayNameSet>(id)?.DisplayName, Is.EqualTo("Renamed"));
        Assert.That(eventStore.FindEvent<ScopeAdded>(id)?.Scope, Is.EqualTo("access"));

        await new SetClientSecretParticipant(eventStore).HandleAsync(new(id, [4, 5, 6], null, TenantId, "test"));

        Assert.That(eventStore.FindEvent<SecretSet>(id, item => item.SecretHash.SequenceEqual(new byte[] { 4, 5, 6 })), Is.Not.Null);

        await new SetClientStatusParticipant(eventStore, idKeyRepository.Object).HandleAsync(new(id, ClientStatus.Deactivated, TenantId, "test"));

        Assert.That(eventStore.FindEvent<Deactivated>(id), Is.Not.Null);

        await new SetClientStatusParticipant(eventStore, idKeyRepository.Object).HandleAsync(new(id, ClientStatus.Removed, TenantId, "test"));

        Assert.That(eventStore.FindEvent<Removed>(id), Is.Not.Null);

        idKeyRepository.Verify(m => m.RemoveAsync(id, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Should_add_and_remove_redirect_uris_async()
    {
        var eventStore = new FixtureEventStore();
        var id = Guid.NewGuid();
        var accessOptions = Options.Create(new AccessOptions());

        await new RegisterClientParticipant(accessOptions, eventStore, new Mock<IIdKeyRepository>().Object).HandleAsync(new(id, "web", ClientType.Public, ClientApplicationType.Web, ClientConsentType.Implicit, new() { DisplayName = "Web" }, TenantId, "test")
        {
            RedirectUris = ["https://app.example.com/callback"]
        });

        Assert.That(eventStore.FindEvent<RedirectUriAdded>(id)?.Uri, Is.EqualTo("https://app.example.com/callback"));

        var add = new AddClientRedirectUriParticipant(accessOptions, eventStore);

        await add.HandleAsync(new(id, ClientRedirectUriType.PostLogout, "https://app.example.com/", TenantId, "test"));
        await add.HandleAsync(new(id, ClientRedirectUriType.PostLogout, "https://app.example.com/", TenantId, "test"));

        Assert.That(eventStore.FindEvent<PostLogoutRedirectUriAdded>(id)?.Uri, Is.EqualTo("https://app.example.com/"));

        var remove = new RemoveClientRedirectUriParticipant(eventStore);

        await remove.HandleAsync(new(id, ClientRedirectUriType.SignIn, "https://app.example.com/callback", TenantId, "test"));
        await remove.HandleAsync(new(id, ClientRedirectUriType.SignIn, "https://app.example.com/callback", TenantId, "test"));

        Assert.That(eventStore.FindEvent<RedirectUriRemoved>(id)?.Uri, Is.EqualTo("https://app.example.com/callback"));
        Assert.That(async () => await add.HandleAsync(new(id, ClientRedirectUriType.SignIn, "http://app.example.com/callback", TenantId, "test")), Throws.TypeOf<DomainException>());
    }
}
