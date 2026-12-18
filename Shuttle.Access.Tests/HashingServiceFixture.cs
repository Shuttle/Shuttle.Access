using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace Shuttle.Access.Tests;

[TestFixture]
public class HashingServiceFixture
{
    private static HashingService GetHashingService(int iterations = AccessOptionsValidator.MinimumPasswordHashIterations)
    {
        return new(Options.Create(new AccessOptions { PasswordHashIterations = iterations }));
    }

    [Test]
    public void Should_verify_a_hashed_password()
    {
        var hashingService = GetHashingService();
        var hash = hashingService.HashPassword("correct horse battery staple");

        Assert.That(hash, Has.Length.EqualTo(53));
        Assert.That(hashingService.VerifyPassword(hash, "correct horse battery staple"), Is.EqualTo(PasswordVerificationResult.Success));
        Assert.That(hashingService.VerifyPassword(hash, "Correct horse battery staple"), Is.EqualTo(PasswordVerificationResult.Failed));
        Assert.That(hashingService.VerifyPassword(hash, string.Empty), Is.EqualTo(PasswordVerificationResult.Failed));
    }

    [Test]
    public void Should_salt_each_hash()
    {
        var hashingService = GetHashingService();

        Assert.That(hashingService.HashPassword("password"), Is.Not.EqualTo(hashingService.HashPassword("password")));
    }

    [Test]
    public void Should_verify_a_legacy_unsalted_sha256_hash_and_request_a_rehash()
    {
        var legacyHash = SHA256.HashData(Encoding.UTF8.GetBytes("legacy-password"));
        var hashingService = GetHashingService();

        Assert.That(hashingService.VerifyPassword(legacyHash, "legacy-password"), Is.EqualTo(PasswordVerificationResult.SuccessRehashNeeded));
        Assert.That(hashingService.VerifyPassword(legacyHash, "wrong-password"), Is.EqualTo(PasswordVerificationResult.Failed));
    }

    [Test]
    public void Should_request_a_rehash_when_the_iteration_count_has_been_raised()
    {
        var hash = GetHashingService(100_000).HashPassword("password");

        Assert.That(GetHashingService(150_000).VerifyPassword(hash, "password"), Is.EqualTo(PasswordVerificationResult.SuccessRehashNeeded));
        Assert.That(GetHashingService(100_000).VerifyPassword(hash, "password"), Is.EqualTo(PasswordVerificationResult.Success));
    }

    [Test]
    public void Should_fail_an_unrecognised_or_tampered_hash()
    {
        var hashingService = GetHashingService();
        var hash = hashingService.HashPassword("password");

        var unknownVersion = (byte[])hash.Clone();
        unknownVersion[0] = 0x7f;

        var tampered = (byte[])hash.Clone();
        tampered[^1] ^= 0x01;

        Assert.That(hashingService.VerifyPassword(unknownVersion, "password"), Is.EqualTo(PasswordVerificationResult.Failed));
        Assert.That(hashingService.VerifyPassword(tampered, "password"), Is.EqualTo(PasswordVerificationResult.Failed));
        Assert.That(hashingService.VerifyPassword([], "password"), Is.EqualTo(PasswordVerificationResult.Failed));
        Assert.That(hashingService.VerifyPassword(new byte[10], "password"), Is.EqualTo(PasswordVerificationResult.Failed));
    }

    [Test]
    public void Should_produce_an_unsalted_sha256_hash()
    {
        var hashingService = new HashingService();

        Assert.That(hashingService.Sha256("value"), Is.EqualTo(SHA256.HashData(Encoding.UTF8.GetBytes("value"))));
    }

    [Test]
    public void Should_hash_passwords_using_the_default_iterations_when_no_options_are_given()
    {
        var hashingService = new HashingService();
        var hash = hashingService.HashPassword("password");

        Assert.That(new HashingService(Options.Create(new AccessOptions())).VerifyPassword(hash, "password"), Is.EqualTo(PasswordVerificationResult.Success));
    }

    [Test]
    public void Should_reject_too_few_iterations_in_the_options()
    {
        var result = new AccessOptionsValidator().Validate(null, new() { PasswordHashIterations = 1_000 });

        Assert.That(result.Failed, Is.True);
    }
}
