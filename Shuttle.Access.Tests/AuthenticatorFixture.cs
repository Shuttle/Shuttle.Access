using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using Shuttle.Access.WebApi;

namespace Shuttle.Access.Tests;

[TestFixture]
public class AuthenticatorFixture
{
    [Test]
    public void Should_register_use_and_remove_an_authenticator()
    {
        var identity = new Identity();

        identity.Register("name", "description", [], "registered-by", true, IdentitySignInMethods.All);

        Assert.That(() => identity.UseAuthenticator(1), Throws.TypeOf<DomainException>());

        identity.RegisterAuthenticator("protected", ["a", "b"], DateTimeOffset.UtcNow);

        Assert.That(identity.HasAuthenticator, Is.True);
        Assert.That(() => identity.RegisterAuthenticator("protected", ["a"], DateTimeOffset.UtcNow), Throws.TypeOf<DomainException>());

        identity.UseAuthenticator(10);

        Assert.That(() => identity.UseAuthenticator(10), Throws.TypeOf<DomainException>(), "Replay of the same time step.");
        Assert.That(() => identity.UseAuthenticator(9), Throws.TypeOf<DomainException>(), "An earlier time step.");

        identity.UseRecoveryCode("A");

        Assert.That(identity.RecoveryCodesRemaining, Is.EqualTo(1));
        Assert.That(() => identity.UseRecoveryCode("a"), Throws.TypeOf<DomainException>(), "A recovery code is used once.");

        identity.RegisterRecoveryCodes(["c", "d", "e"]);

        Assert.That(identity.RecoveryCodesRemaining, Is.EqualTo(3));
        Assert.That(identity.HasRecoveryCode("b"), Is.False);

        identity.RemoveAuthenticator(DateTimeOffset.UtcNow);

        Assert.That(identity.HasAuthenticator, Is.False);
        Assert.That(identity.RecoveryCodesRemaining, Is.Zero);
    }

    [Test]
    public void Should_generate_recovery_codes_that_match_their_hashes()
    {
        var hashingService = new HashingService();
        var (codes, hashes) = RecoveryCodes.Generate(hashingService, 10);

        Assert.That(codes, Has.Count.EqualTo(10));
        Assert.That(codes.Distinct().Count(), Is.EqualTo(10));
        Assert.That(codes[0], Does.Match("^[A-Z2-7]{4}-[A-Z2-7]{4}-[A-Z2-7]{4}-[A-Z2-7]{4}$"));
        Assert.That(hashes[0], Is.EqualTo(RecoveryCodes.Hash(hashingService, codes[0].Replace("-", string.Empty))));
    }

    [Test]
    public void Should_complete_an_enrolment_only_with_a_valid_code_and_the_same_account()
    {
        var accessOptions = Options.Create(new AccessOptions { Mfa = { Issuer = "Shuttle Access (Test)" } });
        var totpService = new TotpService(accessOptions);
        var service = new AuthenticatorEnrolmentService(accessOptions, totpService, new EphemeralDataProtectionProvider());

        var setup = service.Begin("someone@example.com");

        Assert.That(setup.Uri, Does.StartWith("otpauth://totp/Shuttle%20Access%20%28Test%29:someone%40example.com?secret="));
        Assert.That(setup.Uri, Does.Contain("&issuer=Shuttle%20Access%20%28Test%29"));
        Assert.That(setup.QrCodeSvg, Does.Contain("<svg"));

        var secret = Base32Decode(setup.Secret);
        var code = totpService.GetCode(secret, totpService.GetTimeStep(DateTimeOffset.UtcNow));

        Assert.That(service.Complete(setup.SetupToken, "someone-else@example.com", code), Is.Null);
        Assert.That(service.Complete(setup.SetupToken + "x", "someone@example.com", code), Is.Null);
        Assert.That(service.Complete(setup.SetupToken, "someone@example.com", code == "000000" ? "111111" : "000000"), Is.Null);

        var completed = service.Complete(setup.SetupToken, "someone@example.com", code);

        Assert.That(completed, Is.Not.Null);
        Assert.That(completed!.Value.Secret, Is.EqualTo(secret));
        Assert.That(service.Resume(setup.SetupToken, "someone@example.com")!.Secret, Is.EqualTo(setup.Secret));
    }

    private static byte[] Base32Decode(string value)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

        var result = new List<byte>();
        var buffer = 0;
        var bits = 0;

        foreach (var c in value)
        {
            buffer = (buffer << 5) | alphabet.IndexOf(c);
            bits += 5;

            if (bits >= 8)
            {
                result.Add((byte)((buffer >> (bits - 8)) & 0xff));
                bits -= 8;
            }
        }

        return result.ToArray();
    }
}
