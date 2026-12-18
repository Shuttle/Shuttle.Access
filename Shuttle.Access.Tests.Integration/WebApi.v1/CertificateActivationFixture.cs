using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NUnit.Framework;

namespace Shuttle.Access.Tests.Integration.WebApi.v1;

/// <summary>
///     The key rotation runbook: a new signing certificate is published in the JSON Web Key Set at once, but only signs
///     tokens from its `ActivateAt`.
/// </summary>
public class CertificateActivationFixture
{
    private readonly List<string> _paths = [];

    private string Create(string name, X509KeyUsageFlags keyUsage, int expiresInDays, out X509Certificate2 certificate)
    {
        using var rsa = RSA.Create(2048);

        var request = new CertificateRequest($"CN={name}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

        request.CertificateExtensions.Add(new X509KeyUsageExtension(keyUsage, true));

        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(expiresInDays));

        var path = Path.Combine(Path.GetTempPath(), $"shuttle-access-{Guid.NewGuid():N}.pfx");

        File.WriteAllBytes(path, created.Export(X509ContentType.Pfx));

        _paths.Add(path);

        certificate = X509CertificateLoader.LoadCertificate(created.Export(X509ContentType.Cert));

        return path;
    }

    [TearDown]
    public void TearDown()
    {
        foreach (var path in _paths)
        {
            File.Delete(path);
        }

        _paths.Clear();
    }

    [Test]
    [TestCase(false, Description = "The new certificate (which expires last) is not active yet: the current one signs.")]
    [TestCase(true, Description = "The new certificate is active: it signs.")]
    public async Task Should_sign_with_the_active_certificate_and_publish_both_async(bool newCertificateActive)
    {
        var currentPath = Create("current", X509KeyUsageFlags.DigitalSignature, 60, out var current);
        var nextPath = Create("next", X509KeyUsageFlags.DigitalSignature, 365, out var next);
        var encryptionPath = Create("encryption", X509KeyUsageFlags.KeyEncipherment, 365, out _);

        var activateAt = newCertificateActive ? DateTimeOffset.UtcNow.AddMinutes(-1) : DateTimeOffset.UtcNow.AddDays(1);

        await using var factory = ClientCredentialsFixture.GetFactory(configureBuilder: builder =>
        {
            const string section = "Shuttle:Access:AuthorizationServer";

            builder.UseSetting($"{section}:Development:UseEphemeralKeys", "false");
            builder.UseSetting($"{section}:SigningCertificates:0:Path", currentPath);
            builder.UseSetting($"{section}:SigningCertificates:1:Path", nextPath);
            builder.UseSetting($"{section}:SigningCertificates:1:ActivateAt", activateAt.ToString("O"));
            builder.UseSetting($"{section}:EncryptionCertificates:0:Path", encryptionPath);
        });

        using var request = new HttpRequestMessage(HttpMethod.Get, "/");

        await ClientCredentialsFixture.GetInterceptor(factory).ConfigureAsync(request);

        var token = request.Headers.Authorization!.Parameter!;

        async Task<bool> IsSignedByAsync(X509Certificate2 certificate)
        {
            var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
            {
                IssuerSigningKey = new X509SecurityKey(certificate),
                ValidateIssuer = false,
                ValidateAudience = false,
                ValidTypes = ["at+jwt"]
            });

            return result.IsValid;
        }

        Assert.That(await IsSignedByAsync(current), Is.EqualTo(!newCertificateActive));
        Assert.That(await IsSignedByAsync(next), Is.EqualTo(newCertificateActive));

        using var jwks = JsonDocument.Parse(await factory.CreateClient().GetStringAsync("/.well-known/jwks"));

        Assert.That(jwks.RootElement.GetProperty("keys").GetArrayLength(), Is.EqualTo(2));
    }
}
