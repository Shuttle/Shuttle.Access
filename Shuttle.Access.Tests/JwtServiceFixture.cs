using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Moq;
using NUnit.Framework;
using Shuttle.Access.WebApi;

namespace Shuttle.Access.Tests;

[TestFixture]
public class JwtServiceFixture
{
    private const string Issuer = "https://issuer.example.com/";
    private const string Audience = "shuttle-access";

    private sealed class JwksHandler : HttpMessageHandler
    {
        public string Jwks { get; set; } = "{\"keys\":[]}";
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Jwks, Encoding.UTF8, "application/json") });
        }
    }

    private static RsaSecurityKey CreateKey(string keyId)
    {
        return new(RSA.Create(2048)) { KeyId = keyId };
    }

    private static string GetJwks(params RsaSecurityKey[] keys)
    {
        return $$"""{"keys":[{{string.Join(",", keys.Select(key =>
        {
            var parameters = key.Rsa.ExportParameters(false);
            return $$"""{"kty":"RSA","use":"sig","alg":"RS256","kid":"{{key.KeyId}}","n":"{{Base64UrlEncoder.Encode(parameters.Modulus)}}","e":"{{Base64UrlEncoder.Encode(parameters.Exponent)}}"}""";
        }))}}]}""";
    }

    private static string CreateToken(SecurityKey key, string audience = Audience)
    {
        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = audience,
            Expires = DateTime.UtcNow.AddMinutes(5),
            Claims = new Dictionary<string, object> { { "name", "someone" } },
            SigningCredentials = new(key, SecurityAlgorithms.RsaSha256)
        });
    }

    private static JwtService GetService(JwksHandler handler, FixtureTimeProvider timeProvider, Action<IssuerOptions>? configure = null)
    {
        var issuerOptions = new IssuerOptions
        {
            Uri = Issuer,
            // unique per test: the key cache is static
            JwksUri = $"https://issuer.example.com/{Guid.NewGuid():N}/jwks",
            Audiences = [Audience],
            IdentityNameClaimTypes = ["name"]
        };

        configure?.Invoke(issuerOptions);

        var httpClientFactory = new Mock<IHttpClientFactory>();

        httpClientFactory.Setup(m => m.CreateClient(It.IsAny<string>())).Returns(() => new HttpClient(handler, false));

        return new(Options.Create(new AccessAuthenticationOptions { Issuers = [issuerOptions] }), httpClientFactory.Object, null, timeProvider);
    }

    [Test]
    public async Task Should_validate_a_token_and_read_the_identity_name_async()
    {
        var key = CreateKey("key-1");
        var handler = new JwksHandler { Jwks = GetJwks(key) };
        var service = GetService(handler, new(DateTimeOffset.UtcNow));
        var token = CreateToken(key);

        Assert.That((await service.ValidateTokenAsync(token)).IsValid, Is.True);
        var identity = await service.GetIdentityAsync(token);

        Assert.That(identity, Is.Not.Null);
        Assert.That(identity!.Name, Is.EqualTo("someone"));
        Assert.That(identity.AuthenticationMethods, Is.Empty);
    }

    [Test]
    public async Task Should_refetch_the_key_set_when_the_issuer_has_rotated_its_keys_async()
    {
        var timeProvider = new FixtureTimeProvider(DateTimeOffset.UtcNow);
        var oldKey = CreateKey("key-old");
        var newKey = CreateKey("key-new");
        var handler = new JwksHandler { Jwks = GetJwks(oldKey) };
        var service = GetService(handler, timeProvider);

        Assert.That((await service.ValidateTokenAsync(CreateToken(oldKey))).IsValid, Is.True);
        Assert.That(handler.Requests, Is.EqualTo(1));

        handler.Jwks = GetJwks(oldKey, newKey);

        // within the minimum refresh interval the unknown key is not fetched again
        Assert.That((await service.ValidateTokenAsync(CreateToken(newKey))).IsValid, Is.False);
        Assert.That(handler.Requests, Is.EqualTo(1));

        timeProvider.Advance(TimeSpan.FromMinutes(6));

        Assert.That((await service.ValidateTokenAsync(CreateToken(newKey))).IsValid, Is.True);
        Assert.That(handler.Requests, Is.EqualTo(2));
    }

    [Test]
    public async Task Should_not_accept_a_token_issued_for_another_audience_async()
    {
        var key = CreateKey("key-1");
        var service = GetService(new JwksHandler { Jwks = GetJwks(key) }, new(DateTimeOffset.UtcNow));

        Assert.That((await service.ValidateTokenAsync(CreateToken(key, "some-other-application"))).IsValid, Is.False);
    }

    [Test]
    public async Task Should_not_accept_a_token_signed_with_an_unknown_key_async()
    {
        var service = GetService(new JwksHandler { Jwks = GetJwks(CreateKey("key-1")) }, new(DateTimeOffset.UtcNow));

        Assert.That((await service.ValidateTokenAsync(CreateToken(CreateKey("key-1")))).IsValid, Is.False);
    }

    [Test]
    public async Task Should_report_a_malformed_token_as_invalid_without_throwing_async()
    {
        var service = GetService(new JwksHandler(), new(DateTimeOffset.UtcNow));

        var result = await service.ValidateTokenAsync("not-a-jwt");

        Assert.That(result.IsValid, Is.False);
        Assert.That(result.Exception, Is.Not.Null);
    }

    [Test]
    public void Should_require_an_audience_unless_explicitly_disabled()
    {
        var validator = new AccessAuthenticationOptionsValidator();

        IssuerOptions GetIssuerOptions(bool requireAudience) => new()
        {
            Uri = Issuer,
            JwksUri = "https://issuer.example.com/jwks",
            IdentityNameClaimTypes = ["name"],
            RequireAudience = requireAudience
        };

        Assert.That(validator.Validate(null, new() { Issuers = [GetIssuerOptions(true)] }).Failed, Is.True);
        Assert.That(validator.Validate(null, new() { Issuers = [GetIssuerOptions(false)] }).Succeeded, Is.True);
    }
}
