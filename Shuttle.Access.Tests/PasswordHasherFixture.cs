using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace Shuttle.Access.Tests;

[TestFixture]
public class PasswordHasherFixture
{
    private static PasswordHasher GetHasher(int iterations = AccessOptionsValidator.MinimumPasswordHashIterations)
    {
        return new(Options.Create(new AccessOptions { PasswordHashIterations = iterations }));
    }

    [Test]
    public void Should_verify_a_hashed_password()
    {
        var hasher = GetHasher();
        var hash = hasher.Hash("correct horse battery staple");

        Assert.That(hash, Has.Length.EqualTo(53));
        Assert.That(hasher.Verify(hash, "correct horse battery staple"), Is.EqualTo(PasswordVerificationResult.Success));
        Assert.That(hasher.Verify(hash, "Correct horse battery staple"), Is.EqualTo(PasswordVerificationResult.Failed));
        Assert.That(hasher.Verify(hash, string.Empty), Is.EqualTo(PasswordVerificationResult.Failed));
    }

    [Test]
    public void Should_salt_each_hash()
    {
        var hasher = GetHasher();

        Assert.That(hasher.Hash("password"), Is.Not.EqualTo(hasher.Hash("password")));
    }

    [Test]
    public void Should_verify_a_legacy_unsalted_sha256_hash_and_request_a_rehash()
    {
        var legacyHash = SHA256.HashData(Encoding.UTF8.GetBytes("legacy-password"));
        var hasher = GetHasher();

        Assert.That(hasher.Verify(legacyHash, "legacy-password"), Is.EqualTo(PasswordVerificationResult.SuccessRehashNeeded));
        Assert.That(hasher.Verify(legacyHash, "wrong-password"), Is.EqualTo(PasswordVerificationResult.Failed));
    }

    [Test]
    public void Should_request_a_rehash_when_the_iteration_count_has_been_raised()
    {
        var hash = GetHasher(100_000).Hash("password");

        Assert.That(GetHasher(150_000).Verify(hash, "password"), Is.EqualTo(PasswordVerificationResult.SuccessRehashNeeded));
        Assert.That(GetHasher(100_000).Verify(hash, "password"), Is.EqualTo(PasswordVerificationResult.Success));
    }

    [Test]
    public void Should_fail_an_unrecognised_or_tampered_hash()
    {
        var hasher = GetHasher();
        var hash = hasher.Hash("password");

        var unknownVersion = (byte[])hash.Clone();
        unknownVersion[0] = 0x7f;

        var tampered = (byte[])hash.Clone();
        tampered[^1] ^= 0x01;

        Assert.That(hasher.Verify(unknownVersion, "password"), Is.EqualTo(PasswordVerificationResult.Failed));
        Assert.That(hasher.Verify(tampered, "password"), Is.EqualTo(PasswordVerificationResult.Failed));
        Assert.That(hasher.Verify([], "password"), Is.EqualTo(PasswordVerificationResult.Failed));
        Assert.That(hasher.Verify(new byte[10], "password"), Is.EqualTo(PasswordVerificationResult.Failed));
    }

    [Test]
    public void Should_reject_too_few_iterations_in_the_options()
    {
        var result = new AccessOptionsValidator().Validate(null, new() { PasswordHashIterations = 1_000 });

        Assert.That(result.Failed, Is.True);
    }
}
