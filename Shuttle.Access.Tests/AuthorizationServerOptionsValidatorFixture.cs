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
        var options = new AuthorizationServerOptions { Enabled = true, Issuer = "https://access.example.com/" };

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
