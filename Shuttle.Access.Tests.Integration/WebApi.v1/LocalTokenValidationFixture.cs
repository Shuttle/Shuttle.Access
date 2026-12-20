using System.Net.Http.Headers;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Moq;
using NUnit.Framework;
using Shuttle.Access.Query;
using Shuttle.Access.AspNetCore;
using Shuttle.Access.Messages.v1;

namespace Shuttle.Access.Tests.Integration.WebApi.v1;

/// <summary>
///     A downstream application in <see cref="AccessTokenValidation.Local" /> mode validates the authorization server's
///     tokens in-process: Shuttle.Access is called once per session, not per request, and a published session deletion
///     is honoured at once.
/// </summary>
public class LocalTokenValidationFixture
{
    private class CountingHandler(HttpMessageHandler innerHandler) : DelegatingHandler(innerHandler)
    {
        public int SelfRequests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri?.AbsolutePath == "/v1/sessions/self")
            {
                SelfRequests++;
            }

            return base.SendAsync(request, cancellationToken);
        }
    }

    private class Downstream
    {
        public required CountingHandler CountingHandler { get; init; }
        public required SessionCacheInvalidationHandler InvalidationHandler { get; init; }
        public required LocalSessionResolver Resolver { get; init; }
    }

    private static Downstream GetDownstream(FixtureWebApplicationFactory factory)
    {
        var options = Options.Create(new AccessAuthorizationOptions
        {
            BaseAddress = "http://localhost",
            RequireHttpsMetadata = false,
            TokenValidation = AccessTokenValidation.Local
        });

        var countingHandler = new CountingHandler(factory.Server.CreateHandler());

        var httpClientFactory = new Mock<IHttpClientFactory>();

        httpClientFactory.Setup(m => m.CreateClient(DelegatedSessionResolver.HttpClientName)).Returns(() => new(countingHandler, false) { BaseAddress = new("http://localhost") });

        var metadataClient = new HttpClient(factory.Server.CreateHandler()) { BaseAddress = new("http://localhost") };

        var accessTokenValidator = new AccessTokenValidator(options, new ConfigurationManager<OpenIdConnectConfiguration>(
            "http://localhost/.well-known/openid-configuration",
            new OpenIdConnectConfigurationRetriever(),
            new HttpDocumentRetriever(metadataClient) { RequireHttps = false }));

        var cache = new DelegatedSessionCache(options);
        var revokedSessionStore = new RevokedSessionStore(options);
        var accessOptions = Options.Create(new AccessOptions());

        return new()
        {
            CountingHandler = countingHandler,
            InvalidationHandler = new(cache, revokedSessionStore),
            Resolver = new(accessOptions, options, accessTokenValidator, revokedSessionStore, cache, httpClientFactory.Object, new(accessOptions, options, cache, httpClientFactory.Object))
        };
    }

    private static async Task<string> GetTokenAsync(FixtureWebApplicationFactory factory)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");

        await ClientCredentialsFixture.GetInterceptor(factory).ConfigureAsync(request);

        return request.Headers.Authorization!.Parameter!;
    }

    private static Task<SessionResolutionResult> ResolveAsync(Downstream downstream, string authorization)
    {
        var httpContext = new DefaultHttpContext();

        httpContext.Request.Headers.Authorization = authorization;

        return downstream.Resolver.ResolveAsync(httpContext);
    }

    [Test]
    public async Task Should_call_shuttle_access_once_per_session_async()
    {
        await using var factory = ClientCredentialsFixture.GetFactory();

        var downstream = GetDownstream(factory);
        var token = await GetTokenAsync(factory);

        for (var i = 0; i < 100; i++)
        {
            var result = await ResolveAsync(downstream, $"Bearer {token}");

            Assert.That(result.IsAuthenticated, Is.True, result.FailureReason);
            Assert.That(result.Session!.HasPermission(new AccessOptions().SystemTenantId, "access://identities/view"), Is.True);
        }

        // a renewed token of the same session is served from the cache as well
        Assert.That((await ResolveAsync(downstream, $"Bearer {await GetTokenAsync(factory)}")).IsAuthenticated, Is.True);

        Assert.That(downstream.CountingHandler.SelfRequests, Is.EqualTo(1));
    }

    [Test]
    public async Task Should_refuse_a_tampered_token_without_calling_shuttle_access_async()
    {
        await using var factory = ClientCredentialsFixture.GetFactory();

        var downstream = GetDownstream(factory);
        var token = await GetTokenAsync(factory);
        var parts = token.Split('.');

        // a different (still well-formed) signature
        parts[2] = parts[2][..^4] + (parts[2].EndsWith("AAAA") ? "BBBB" : "AAAA");

        var result = await ResolveAsync(downstream, $"Bearer {string.Join('.', parts)}");

        Assert.That(result.IsFailure, Is.True);
        Assert.That(downstream.CountingHandler.SelfRequests, Is.Zero);
    }

    [Test]
    public async Task Should_refuse_a_token_of_a_deleted_session_at_once_async()
    {
        await using var factory = ClientCredentialsFixture.GetFactory();

        var downstream = GetDownstream(factory);
        var token = await GetTokenAsync(factory);

        var result = await ResolveAsync(downstream, $"Bearer {token}");

        Assert.That(result.IsAuthenticated, Is.True, result.FailureReason);

        // as published by Shuttle.Access and received through `AddAccessSessionCacheInvalidation`
        await downstream.InvalidationHandler.HandleAsync(new SessionDeleted
        {
            Id = result.Session!.Id,
            IdentityId = result.Session.IdentityId,
            IdentityName = result.Session.IdentityName
        });

        result = await ResolveAsync(downstream, $"Bearer {token}");

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.FailureReason, Is.EqualTo(Access.Resources.SessionEnded));
        Assert.That(downstream.CountingHandler.SelfRequests, Is.EqualTo(1));
    }

    [Test]
    public async Task Should_reload_the_session_after_it_was_refreshed_async()
    {
        await using var factory = ClientCredentialsFixture.GetFactory();

        var downstream = GetDownstream(factory);
        var token = await GetTokenAsync(factory);

        var result = await ResolveAsync(downstream, $"Bearer {token}");

        // e.g. a role of the identity was given another permission
        await downstream.InvalidationHandler.HandleAsync(new SessionRefreshed
        {
            Id = result.Session!.Id,
            IdentityId = result.Session.IdentityId,
            IdentityName = result.Session.IdentityName
        });

        Assert.That((await ResolveAsync(downstream, $"Bearer {token}")).IsAuthenticated, Is.True);
        Assert.That(downstream.CountingHandler.SelfRequests, Is.EqualTo(2));
    }

    [Test]
    public async Task Should_delegate_other_credentials_async()
    {
        await using var factory = ClientCredentialsFixture.GetFactory();

        var downstream = GetDownstream(factory);

        await ResolveAsync(downstream, $"Shuttle.Access token={Guid.NewGuid():D}");

        Assert.That(downstream.CountingHandler.SelfRequests, Is.EqualTo(1));
    }
}
