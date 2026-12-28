using System.Security.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using Shuttle.Access.RestClient;

namespace Shuttle.Access.Tests;

[TestFixture]
public class BearerAuthenticationInterceptorFixture
{
    private readonly FixtureTimeProvider _timeProvider = new(new(2026, 12, 28, 8, 0, 0, TimeSpan.Zero));
    private readonly Guid _tenantId = Guid.NewGuid();
    private int _requested;

    [SetUp]
    public void SetUp()
    {
        _requested = 0;
    }

    [Test]
    public async Task Should_reuse_a_token_until_shortly_before_it_expires()
    {
        var interceptor = GetInterceptor(() => new($"token-{++_requested}", _timeProvider.Now.AddHours(1)));

        Assert.That(await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => GetTokenAsync(interceptor))), Is.All.EqualTo("token-1"));

        _timeProvider.Advance(TimeSpan.FromMinutes(54));

        Assert.That(await GetTokenAsync(interceptor), Is.EqualTo("token-1"));

        // the default renew tolerance is 5 minutes
        _timeProvider.Advance(TimeSpan.FromMinutes(1));

        Assert.That(await GetTokenAsync(interceptor), Is.EqualTo("token-2"));
        Assert.That(await GetTokenAsync(interceptor), Is.EqualTo("token-2"));
    }

    [Test]
    public async Task Should_request_a_token_for_each_request_when_the_expiry_is_not_known()
    {
        var interceptor = GetInterceptor(() => new($"token-{++_requested}"));

        Assert.That(await GetTokenAsync(interceptor), Is.EqualTo("token-1"));
        Assert.That(await GetTokenAsync(interceptor), Is.EqualTo("token-2"));
    }

    [Test]
    public async Task Should_request_a_token_again_after_a_failure()
    {
        var interceptor = GetInterceptor(() => ++_requested == 1 ? null! : new($"token-{_requested}", _timeProvider.Now.AddHours(1)));
        var isFailed = false;

        try
        {
            await GetTokenAsync(interceptor);
        }
        catch (AuthenticationException)
        {
            isFailed = true;
        }

        Assert.That(isFailed, Is.True);
        Assert.That(await GetTokenAsync(interceptor), Is.EqualTo("token-2"));
    }

    [Test]
    public async Task Should_reuse_a_token_when_registered_with_the_access_client()
    {
        var services = new ServiceCollection();

        services
            .AddAccessClient(options => options.BaseAddress = "http://localhost")
            .UseBearerAuthenticationProvider(options => options.GetBearerAuthenticationContextAsync = (_, _) => Task.FromResult(new BearerAuthenticationContext($"token-{++_requested}", DateTimeOffset.UtcNow.AddHours(1))));

        await using var serviceProvider = services.BuildServiceProvider();

        Assert.That(await GetTokenAsync(serviceProvider.GetRequiredService<IAuthenticationInterceptor>()), Is.EqualTo("token-1"));
        Assert.That(await GetTokenAsync(serviceProvider.GetRequiredService<IAuthenticationInterceptor>()), Is.EqualTo("token-1"));
    }

    // the tenant has to be sent along with a token that is reused too
    [Test]
    public async Task Should_always_add_the_tenant()
    {
        var interceptor = GetInterceptor(() => new("token", _timeProvider.Now.AddHours(1)));

        for (var i = 0; i < 2; i++)
        {
            using var request = new HttpRequestMessage();

            await interceptor.ConfigureAsync(request);

            Assert.That(request.Headers.GetValues(AccessClient.TenantIdHeaderName), Is.EqualTo(new[] { $"{_tenantId:D}" }));
        }
    }

    private BearerAuthenticationInterceptor GetInterceptor(Func<BearerAuthenticationContext> getContext)
    {
        var options = new BearerAuthenticationInterceptorOptions
        {
            TenantId = _tenantId,
            GetBearerAuthenticationContextAsync = (_, _) => Task.FromResult(getContext())
        };

        return new(Options.Create(options), new ServiceCollection().BuildServiceProvider(), Options.Create(new AccessClientOptions()), _timeProvider);
    }

    private static async Task<string?> GetTokenAsync(IAuthenticationInterceptor interceptor)
    {
        using var request = new HttpRequestMessage();

        await interceptor.ConfigureAsync(request);

        Assert.That(request.Headers.Authorization?.Scheme, Is.EqualTo("Bearer"));

        return request.Headers.Authorization?.Parameter;
    }
}
