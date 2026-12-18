using System.Security.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Moq;
using NUnit.Framework;
using Shuttle.Access.Application;
using Shuttle.Access.RestClient;
using Shuttle.Access.SqlServer;
using Shuttle.Mediator;

namespace Shuttle.Access.Tests.Integration.WebApi.v1;

/// <summary>
///     The authorization server issues a client credentials token that the web API (and therefore every application
///     secured by `Shuttle.Access.AspNetCore`, which forwards the token to `GET /v1/sessions/self`) accepts.
/// </summary>
public class ClientCredentialsFixture
{
    private const string ClientId = "service";
    private const string ClientSecret = "service-secret";

    private static readonly Guid IdentityId = Guid.NewGuid();
    private const string IdentityName = "service-identity";

    internal static FixtureWebApplicationFactory GetFactory(Action<SqlServer.Models.Client>? configureClient = null, Action<IWebHostBuilder>? configureBuilder = null)
    {
        var databaseName = Guid.NewGuid().ToString("N");

        var factory = new FixtureWebApplicationFactory(builder =>
        {
            builder.UseSetting("Shuttle:Access:AuthorizationServer:Enabled", "true");
            builder.UseSetting("Shuttle:Access:AuthorizationServer:Issuer", "http://localhost/");
            builder.UseSetting("Shuttle:Access:AuthorizationServer:PruneInterval", "00:00:00");
            builder.UseSetting("Shuttle:Access:AuthorizationServer:Development:Enabled", "true");
            builder.UseSetting("Shuttle:Access:AuthorizationServer:Development:AllowHttp", "true");
            builder.UseSetting("Shuttle:Access:AuthorizationServer:Development:UseDevelopmentCertificates", "false");
            builder.UseSetting("Shuttle:Access:AuthorizationServer:Development:UseEphemeralKeys", "true");

            configureBuilder?.Invoke(builder);
        }, useAccessSessionResolver: true, configureServices: services =>
        {
            services.RemoveAll<DbContextOptions<AccessDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AccessDbContext>>();

            services.AddDbContext<AccessDbContext>(options => options
                .UseInMemoryDatabase(databaseName)
                .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        });

        var session = new Query.Session
        {
            Id = Guid.NewGuid(),
            IdentityId = IdentityId,
            IdentityName = IdentityName,
            Permissions = [new() { Id = Guid.NewGuid(), Name = "access://identities/view", TenantId = new AccessOptions().SystemTenantId }],
            DateRegistered = DateTimeOffset.UtcNow,
            ExpiryDate = DateTimeOffset.UtcNow.AddHours(1)
        };

        factory.ClientQuery.Setup(m => m.SearchAsync(It.IsAny<Query.Client.Specification>(), It.IsAny<CancellationToken>())).ReturnsAsync([
            new Query.Client { Id = Guid.NewGuid(), ClientId = ClientId, IdentityId = IdentityId, Status = ClientStatus.Active }
        ]);

        factory.IdentityQuery.Setup(m => m.SearchAsync(It.IsAny<Query.Identity.Specification>(), It.IsAny<CancellationToken>())).ReturnsAsync([
            new Query.Identity { Id = IdentityId, Name = IdentityName, DateActivated = DateTimeOffset.UtcNow }
        ]);

        factory.Mediator.Setup(m => m.SendAsync<MediatorMiddleware>(It.IsAny<SessionRequest>(), It.IsAny<CancellationToken>()))
            .Callback<object, CancellationToken>((message, _) => ((SessionRequest)message).Registered(Guid.NewGuid(), session))
            .ReturnsAsync(true);

        factory.SessionQuery.Setup(m => m.SearchAsync(It.IsAny<Query.Session.Specification>(), It.IsAny<CancellationToken>())).ReturnsAsync([session]);

        using var scope = factory.Services.CreateScope();

        var accessDbContext = scope.ServiceProvider.GetRequiredService<AccessDbContext>();

        var client = new SqlServer.Models.Client
        {
            Id = Guid.NewGuid(),
            ClientId = ClientId,
            DisplayName = "Service",
            ClientType = (int)ClientType.Confidential,
            ApplicationType = (int)ClientApplicationType.Web,
            ConsentType = (int)ClientConsentType.Implicit,
            IdentityId = IdentityId,
            GrantTypes = [ClientGrantTypes.ClientCredentials],
            Scopes = [AccessScopes.Access],
            SecretHash = scope.ServiceProvider.GetRequiredService<IHashingService>().HashPassword(ClientSecret),
            Status = (int)ClientStatus.Active
        };

        configureClient?.Invoke(client);

        var application = new OpenIddict.EntityFrameworkCore.Models.OpenIddictEntityFrameworkCoreApplication<Guid>();

        client.ApplyTo(application);

        accessDbContext.ClientApplications.Add(application);
        accessDbContext.SaveChanges();

        return factory;
    }

    internal static ClientCredentialsAuthenticationInterceptor GetInterceptor(FixtureWebApplicationFactory factory, string clientSecret = ClientSecret)
    {
        var httpClientFactory = new Mock<IHttpClientFactory>();

        httpClientFactory.Setup(m => m.CreateClient(It.IsAny<string>())).Returns(() =>
        {
            var httpClient = factory.CreateClient();

            // the token request authenticates the client itself, not a session
            httpClient.DefaultRequestHeaders.Authorization = null;

            return httpClient;
        });

        return new(Options.Create(new AccessClientOptions { BaseAddress = "http://localhost" }), Options.Create(new ClientCredentialsAuthenticationInterceptorOptions
        {
            ClientId = ClientId,
            ClientSecret = clientSecret
        }), httpClientFactory.Object);
    }

    [Test]
    public async Task Should_accept_a_client_credentials_token_async()
    {
        await using var factory = GetFactory();

        var interceptor = GetInterceptor(factory);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/sessions/self");

        await interceptor.ConfigureAsync(request);

        Assert.That(request.Headers.Authorization?.Scheme, Is.EqualTo("Bearer"));

        var httpClient = factory.CreateClient();

        httpClient.DefaultRequestHeaders.Authorization = null;

        using var response = await httpClient.SendAsync(request);

        Assert.That(response.IsSuccessStatusCode, Is.True, await response.Content.ReadAsStringAsync());
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain(IdentityName));

        // a second request reuses the cached token
        using var second = new HttpRequestMessage(HttpMethod.Get, "/v1/sessions/self");

        await interceptor.ConfigureAsync(second);

        Assert.That(second.Headers.Authorization?.Parameter, Is.EqualTo(request.Headers.Authorization?.Parameter));
    }

    [Test]
    public async Task Should_publish_the_discovery_document_and_json_web_key_set_async()
    {
        await using var factory = GetFactory();

        var httpClient = factory.CreateClient();

        var discovery = await httpClient.GetStringAsync("/.well-known/openid-configuration");

        Assert.That(discovery, Does.Contain("\"token_endpoint\""));
        Assert.That(discovery, Does.Contain("\"introspection_endpoint\""));
        Assert.That(discovery, Does.Contain("\"revocation_endpoint\""));
        Assert.That(discovery, Does.Contain("client_credentials"));

        Assert.That(await httpClient.GetStringAsync("/.well-known/jwks"), Does.Contain("\"keys\""));
    }

    [Test]
    public async Task Should_refuse_an_invalid_secret_async()
    {
        await using var factory = GetFactory();

        using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/sessions/self");

        Assert.That(async () => await GetInterceptor(factory, "wrong-secret").ConfigureAsync(request), Throws.TypeOf<AuthenticationException>().With.Message.Contains("invalid_client"));
    }

    [Test]
    public async Task Should_refuse_an_expired_secret_async()
    {
        await using var factory = GetFactory(client => client.SecretExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1));

        using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/sessions/self");

        Assert.That(async () => await GetInterceptor(factory).ConfigureAsync(request), Throws.TypeOf<AuthenticationException>().With.Message.Contains("invalid_client"));
    }

    [Test]
    public async Task Should_refuse_a_deactivated_client_async()
    {
        await using var factory = GetFactory(client => client.Status = (int)ClientStatus.Deactivated);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/v1/sessions/self");

        Assert.That(async () => await GetInterceptor(factory).ConfigureAsync(request), Throws.TypeOf<AuthenticationException>());
    }

    [Test]
    public async Task Should_refuse_a_token_without_the_access_audience_async()
    {
        await using var factory = GetFactory();

        var httpClient = factory.CreateClient();

        httpClient.DefaultRequestHeaders.Authorization = new("Basic", Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{ClientId}:{ClientSecret}")));

        using var tokenResponse = await httpClient.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "client_credentials" }));

        Assert.That(tokenResponse.IsSuccessStatusCode, Is.True, await tokenResponse.Content.ReadAsStringAsync());

        var accessToken = System.Text.Json.JsonDocument.Parse(await tokenResponse.Content.ReadAsStringAsync()).RootElement.GetProperty("access_token").GetString();

        httpClient.DefaultRequestHeaders.Authorization = new("Bearer", accessToken);

        using var response = await httpClient.GetAsync("/v1/sessions/self");

        // `GET /v1/sessions/self` answers a caller without a session with `400 Bad Request`
        Assert.That(response.IsSuccessStatusCode, Is.False);
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Not.Contain(IdentityName));
    }
}
