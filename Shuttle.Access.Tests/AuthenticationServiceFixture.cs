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

    private class FixtureSecretProtector : IAuthenticatorSecretProtector
    {
        public string Protect(byte[] secret)
        {
            return Convert.ToBase64String(secret);
        }

        public byte[] Unprotect(string protectedSecret)
        {
            return Convert.FromBase64String(protectedSecret);
        }
    }

    private static readonly byte[] Secret = Encoding.ASCII.GetBytes("12345678901234567890");

    private static async Task<(AuthenticationService Service, FixtureEventStore EventStore, Guid Id)> GetServiceAsync(byte[] passwordHash, bool activated = true, AccessOptions? accessOptions = null, IEnumerable<string>? recoveryCodeHashes = null, bool withAuthenticator = false)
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

        if (withAuthenticator)
        {
            stream.Add(new AuthenticatorRegistered { ProtectedSecret = Convert.ToBase64String(Secret), RecoveryCodeHashes = recoveryCodeHashes?.ToList() ?? ["unused"], RegisteredAt = DateTimeOffset.UtcNow });
        }

        await eventStore.SaveAsync(stream);

        var options = Options.Create(accessOptions ?? AccessOptions);
        var service = new AuthenticationService(
            options,
            eventStore,
            idKeyRepository.Object,
            new HashingService(options),
            new SignInLockout(options, new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()))),
            new TotpService(options),
            new FixtureSecretProtector());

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

    private static string CurrentCode()
    {
        var totpService = new TotpService(Options.Create(AccessOptions));

        return totpService.GetCode(Secret, totpService.GetTimeStep(DateTimeOffset.UtcNow));
    }

    [Test]
    public async Task Should_require_the_second_factor_of_an_identity_with_an_authenticator_async()
    {
        var (service, eventStore, id) = await GetServiceAsync(new HashingService(Options.Create(AccessOptions)).HashPassword(Password), withAuthenticator: true);

        Assert.That((await service.AuthenticateAsync(IdentityName, Password)).Status, Is.EqualTo(AuthenticationStatus.SecondFactorRequired));
        Assert.That((await service.AuthenticateAsync(IdentityName, "wrong", CurrentCode())).Status, Is.EqualTo(AuthenticationStatus.Failed), "Wrong password, right code.");

        var code = CurrentCode();
        var result = await service.AuthenticateAsync(IdentityName, Password, code);

        Assert.That(result.Status, Is.EqualTo(AuthenticationStatus.Authenticated));
        Assert.That(result.SecondFactor, Is.EqualTo(SecondFactorType.Authenticator));
        Assert.That(eventStore.FindEvent<AuthenticatorUsed>(id), Is.Not.Null);

        // replay of the same code
        Assert.That((await service.AuthenticateAsync(IdentityName, Password, code)).Status, Is.EqualTo(AuthenticationStatus.Failed));
    }

    [Test]
    public async Task Should_accept_a_recovery_code_once_async()
    {
        var hashingService = new HashingService(Options.Create(AccessOptions));
        var (codes, hashes) = RecoveryCodes.Generate(hashingService, 2);
        var (service, eventStore, id) = await GetServiceAsync(hashingService.HashPassword(Password), recoveryCodeHashes: hashes, withAuthenticator: true);

        var result = await service.VerifySecondFactorAsync(IdentityName, codes[0].ToLowerInvariant());

        Assert.That(result.Status, Is.EqualTo(AuthenticationStatus.Authenticated));
        Assert.That(result.SecondFactor, Is.EqualTo(SecondFactorType.RecoveryCode));
        Assert.That(eventStore.FindEvent<RecoveryCodeUsed>(id), Is.Not.Null);
        Assert.That((await service.VerifySecondFactorAsync(IdentityName, codes[0])).Authenticated, Is.False);
    }

    [Test]
    public async Task Should_require_enrolment_when_a_second_factor_is_required_async()
    {
        var accessOptions = new AccessOptions
        {
            PasswordHashIterations = AccessOptionsValidator.MinimumPasswordHashIterations,
            Mfa = { Required = true }
        };

        var (service, _, _) = await GetServiceAsync(new HashingService(Options.Create(accessOptions)).HashPassword(Password), accessOptions: accessOptions);

        Assert.That((await service.AuthenticateAsync(IdentityName, Password)).Status, Is.EqualTo(AuthenticationStatus.SecondFactorEnrolmentRequired));
        Assert.That((await service.AuthenticateAsync(IdentityName, "wrong")).Status, Is.EqualTo(AuthenticationStatus.Failed));
    }

    [Test]
    public async Task Should_lock_out_after_repeated_wrong_codes_async()
    {
        var (service, _, _) = await GetServiceAsync(new HashingService(Options.Create(AccessOptions)).HashPassword(Password), withAuthenticator: true);

        Assert.That((await service.VerifySecondFactorAsync(IdentityName, "000000")).Authenticated, Is.False);
        Assert.That((await service.VerifySecondFactorAsync(IdentityName, "000000")).Authenticated, Is.False);
        Assert.That((await service.VerifySecondFactorAsync(IdentityName, CurrentCode())).Authenticated, Is.False);
    }
}
