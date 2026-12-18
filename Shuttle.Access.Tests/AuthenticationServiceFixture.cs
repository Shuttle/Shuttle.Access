using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Moq;
using NUnit.Framework;
using Shuttle.Access.Events.Identity.v1;
using Shuttle.Access.SqlServer;
using Shuttle.Recall.SqlServer.Storage;

namespace Shuttle.Access.Tests;

[TestFixture]
public class AuthenticationServiceFixture
{
    private const string IdentityName = "someone";
    private const string Password = "the-password";

    private static readonly AccessOptions AccessOptions = new()
    {
        PasswordHashIterations = AccessOptionsValidator.MinimumPasswordHashIterations,
        SignInMaxFailedAttempts = 2
    };

    private static async Task<(AuthenticationService Service, FixtureEventStore EventStore, Guid Id)> GetServiceAsync(byte[] passwordHash, bool activated = true)
    {
        var id = Guid.NewGuid();
        var eventStore = new FixtureEventStore();
        var idKeyRepository = new Mock<IIdKeyRepository>();

        idKeyRepository.Setup(m => m.FindAsync(Identity.Key(IdentityName), It.IsAny<CancellationToken>())).ReturnsAsync(id);

        var stream = await eventStore.GetAsync(id);

        stream.Add(new Registered { Name = IdentityName, PasswordHash = passwordHash, DateRegistered = DateTimeOffset.UtcNow });

        if (activated)
        {
            stream.Add(new Activated { DateActivated = DateTimeOffset.UtcNow });
        }

        await eventStore.SaveAsync(stream);

        var options = Options.Create(AccessOptions);
        var service = new AuthenticationService(
            options,
            eventStore,
            idKeyRepository.Object,
            new HashingService(options),
            new SignInLockout(options, new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()))));

        return (service, eventStore, id);
    }

    [Test]
    public async Task Should_authenticate_and_upgrade_a_legacy_password_hash_async()
    {
        var (service, eventStore, id) = await GetServiceAsync(SHA256.HashData(Encoding.UTF8.GetBytes(Password)));

        var result = await service.AuthenticateAsync(IdentityName, Password);

        Assert.That(result.Authenticated, Is.True);

        var passwordSet = eventStore.FindEvent<PasswordSet>(id);

        Assert.That(passwordSet, Is.Not.Null);
        Assert.That(new HashingService(Options.Create(AccessOptions)).VerifyPassword(passwordSet!.PasswordHash, Password), Is.EqualTo(PasswordVerificationResult.Success));
    }

    [Test]
    public async Task Should_not_rehash_a_current_password_hash_async()
    {
        var (service, eventStore, id) = await GetServiceAsync(new HashingService(Options.Create(AccessOptions)).HashPassword(Password));

        Assert.That((await service.AuthenticateAsync(IdentityName, Password)).Authenticated, Is.True);
        Assert.That(eventStore.FindEvent<PasswordSet>(id), Is.Null);
    }

    [Test]
    public async Task Should_not_authenticate_an_identity_that_has_not_been_activated_async()
    {
        var (service, _, _) = await GetServiceAsync(new HashingService(Options.Create(AccessOptions)).HashPassword(Password), false);

        Assert.That((await service.AuthenticateAsync(IdentityName, Password)).Authenticated, Is.False);
    }

    [Test]
    public async Task Should_refuse_even_the_correct_password_once_locked_out_async()
    {
        var (service, _, _) = await GetServiceAsync(new HashingService(Options.Create(AccessOptions)).HashPassword(Password));

        Assert.That((await service.AuthenticateAsync(IdentityName, "wrong")).Authenticated, Is.False);
        Assert.That((await service.AuthenticateAsync(IdentityName, "wrong")).Authenticated, Is.False);
        Assert.That((await service.AuthenticateAsync(IdentityName, Password)).Authenticated, Is.False);
    }
}
