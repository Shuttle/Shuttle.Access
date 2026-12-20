using Microsoft.Extensions.Hosting;
using Moq;
using NUnit.Framework;
using Shuttle.Access.WebApi;

namespace Shuttle.Access.Tests;

[TestFixture]
public class AuthorizationServerOptionsValidatorFixture
{
    private static AuthorizationServerOptionsValidator GetValidator(string environmentName = "Development")
    {
        var hostEnvironment = new Mock<IHostEnvironment>();

        hostEnvironment.Setup(m => m.EnvironmentName).Returns(environmentName);

        return new(hostEnvironment.Object);
    }

    private static AuthorizationServerOptions GetDevelopmentOptions()
    {
        return new()
        {
            Enabled = true,
            Issuer = "http://localhost:5599/",
            Development = new() { Enabled = true, AllowHttp = true, UseEphemeralKeys = true }
        };
    }

    private static AuthorizationServerOptions GetProductionOptions()
    {
        return new()
        {
            Enabled = true,
            Issuer = "https://access.example.com/",
            SigningCertificates = [new() { KeyVaultUri = "https://kv.vault.azure.net/", CertificateName = "access-signing", Version = "v1" }],
            EncryptionCertificates = [new() { KeyVaultUri = "https://kv.vault.azure.net/", CertificateName = "access-encryption" }],
            DataProtection = new() { PersistKeysToDatabase = true, KeyVaultKeyIdentifier = "https://kv.vault.azure.net/keys/access-data-protection" }
        };
    }

    [Test]
    public void Should_accept_the_production_profile()
    {
        Assert.That(GetValidator("Production").Validate(null, GetProductionOptions()).Succeeded, Is.True);
    }

    [Test]
    public void Should_refuse_an_incomplete_key_vault_certificate()
    {
        var options = GetProductionOptions();

        options.SigningCertificates[0].CertificateName = string.Empty;

        Assert.That(GetValidator("Production").Validate(null, options).Failed, Is.True);

        options = GetProductionOptions();

        options.SigningCertificates[0].KeyVaultUri = "http://kv.vault.azure.net/";

        Assert.That(GetValidator("Production").Validate(null, options).Failed, Is.True);

        options = GetProductionOptions();

        options.SigningCertificates[0].Thumbprint = "also-a-thumbprint";

        Assert.That(GetValidator("Production").Validate(null, options).Failed, Is.True);
    }

    [Test]
    public void Should_require_an_active_certificate()
    {
        var options = GetProductionOptions();

        options.SigningCertificates.Add(new() { KeyVaultUri = "https://kv.vault.azure.net/", CertificateName = "access-signing", Version = "v2", ActivateAt = DateTimeOffset.UtcNow.AddDays(1) });

        Assert.That(GetValidator("Production").Validate(null, options).Succeeded, Is.True);

        options.SigningCertificates.RemoveAt(0);

        Assert.That(GetValidator("Production").Validate(null, options).Failed, Is.True);
    }

    [Test]
    public void Should_require_a_protected_shared_key_ring_outside_development()
    {
        var options = GetProductionOptions();

        options.DataProtection.PersistKeysToDatabase = false;

        Assert.That(GetValidator("Production").Validate(null, options).Failed, Is.True);

        options = GetProductionOptions();

        options.DataProtection.KeyVaultKeyIdentifier = string.Empty;

        Assert.That(GetValidator("Production").Validate(null, options).Failed, Is.True, "Unprotected.");

        options.DataProtection.Certificate = new() { Thumbprint = "data-protection" };

        Assert.That(GetValidator("Production").Validate(null, options).Succeeded, Is.True);

        options.DataProtection.KeyVaultKeyIdentifier = "https://kv.vault.azure.net/keys/access-data-protection";

        Assert.That(GetValidator("Production").Validate(null, options).Failed, Is.True, "Both.");
    }

    [Test]
    public void Should_accept_disabled_options()
    {
        Assert.That(GetValidator("Production").Validate(null, new() { Issuer = "not-a-uri" }).Succeeded, Is.True);
    }

    [Test]
    public void Should_accept_the_development_profile_in_development()
    {
        Assert.That(GetValidator().Validate(null, GetDevelopmentOptions()).Succeeded, Is.True);
    }

    [Test]
    public void Should_refuse_the_development_profile_in_production()
    {
        Assert.That(GetValidator("Production").Validate(null, GetDevelopmentOptions()).Failed, Is.True);
    }

    [TestCase("")]
    [TestCase("localhost")]
    public void Should_refuse_an_issuer_that_is_not_absolute(string issuer)
    {
        var options = GetDevelopmentOptions();

        options.Issuer = issuer;

        Assert.That(GetValidator().Validate(null, options).Failed, Is.True);
    }

    [Test]
    public void Should_refuse_an_http_issuer_unless_http_is_allowed()
    {
        var options = GetDevelopmentOptions();

        options.Development.AllowHttp = false;

        Assert.That(GetValidator().Validate(null, options).Failed, Is.True);
    }

    [Test]
    public void Should_require_certificates_outside_development()
    {
        var options = GetProductionOptions();

        options.SigningCertificates.Clear();
        options.EncryptionCertificates.Clear();

        Assert.That(GetValidator("Production").Validate(null, options).Failed, Is.True);

        options.SigningCertificates.Add(new() { Thumbprint = "signing" });
        options.EncryptionCertificates.Add(new() { Path = "encryption.pfx" });

        Assert.That(GetValidator("Production").Validate(null, options).Succeeded, Is.True);

        options.EncryptionCertificates[0].Thumbprint = "both";

        Assert.That(GetValidator("Production").Validate(null, options).Failed, Is.True);
    }

    [Test]
    public void Should_limit_the_access_token_lifetime_outside_development()
    {
        var options = new AuthorizationServerOptions
        {
            Enabled = true,
            Issuer = "https://access.example.com/",
            AccessTokenLifetime = TimeSpan.FromHours(2),
            SigningCertificates = [new() { Thumbprint = "signing" }],
            EncryptionCertificates = [new() { Thumbprint = "encryption" }]
        };

        Assert.That(GetValidator("Production").Validate(null, options).Failed, Is.True);
    }

    [Test]
    public void Should_refuse_development_settings_without_the_development_profile()
    {
        var options = GetDevelopmentOptions();

        options.Issuer = "https://access.example.com/";
        options.Development.Enabled = false;

        Assert.That(GetValidator().Validate(null, options).Failed, Is.True);
    }

    [Test]
    public void Should_refuse_non_positive_lifetimes()
    {
        foreach (var configure in new Action<AuthorizationServerOptions>[]
                 {
                     options => options.AuthorizationCodeLifetime = TimeSpan.Zero,
                     options => options.IdentityTokenLifetime = TimeSpan.Zero,
                     options => options.RefreshTokenLifetime = TimeSpan.Zero,
                     options => options.RefreshTokenReuseLeeway = TimeSpan.FromSeconds(-1),
                     options => options.SignIn.CookieName = " "
                 })
        {
            var options = GetDevelopmentOptions();

            configure(options);

            Assert.That(GetValidator().Validate(null, options).Failed, Is.True);
        }
    }
}
