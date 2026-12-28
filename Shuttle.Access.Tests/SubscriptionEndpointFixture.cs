using System.Net;
using Asp.Versioning;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using NUnit.Framework;
using Refit;
using Shuttle.Access.Application;
using Shuttle.Access.AspNetCore;
using Shuttle.Access.Hosting;
using Shuttle.Access.Messages.v1;
using Shuttle.Access.RestClient;
using Shuttle.Access.RestClient.v1;
using Shuttle.Access.SqlServer;
using Shuttle.Access.WebApi;
using Shuttle.Hopper;
using Shuttle.Mediator;

namespace Shuttle.Access.Tests;

/// <summary>
///     Calls the endpoints with the REST client, over HTTP on the loopback address, with the real authorization, policy,
///     repository and queries.  Only the database is in memory.
/// </summary>
[TestFixture]
public class SubscriptionEndpointFixture
{
    private const string Inbox = "rabbitmq://./sample-work";

    private static readonly string Revoked = typeof(TenantAccessRevoked).FullName!;
    private static readonly string Granted = typeof(TenantAccessGranted).FullName!;

    private static readonly Guid SystemTenantId = new AccessOptions().SystemTenantId;

    private static readonly Dictionary<string, Query.Session> Sessions = new[]
    {
        GetSession("application", SystemTenantId, AccessPermissions.Subscriptions.Register),
        GetSession("other-application", SystemTenantId, AccessPermissions.Subscriptions.Register),
        GetSession("viewer", SystemTenantId, AccessPermissions.Subscriptions.View),
        GetSession("manager", SystemTenantId, AccessPermissions.Subscriptions.Manage),
        GetSession("tenant-administrator", Guid.NewGuid(), AccessPermissions.Administrator),
        GetSession("other-permission", SystemTenantId, AccessPermissions.TenantAccessGrants.Delegate)
    }.ToDictionary(item => item.IdentityName);

    private WebApplication _app = null!;

    private static Query.Session GetSession(string name, Guid tenantId, string permission)
    {
        return new()
        {
            Id = Guid.NewGuid(),
            IdentityId = Guid.NewGuid(),
            IdentityName = name,
            Permissions = [new() { Id = Guid.NewGuid(), Name = permission, TenantId = tenantId }],
            ExpiryDate = DateTimeOffset.UtcNow.AddHours(1)
        };
    }

    [SetUp]
    public async Task SetUp()
    {
        var builder = WebApplication.CreateSlimBuilder();
        var databaseName = $"{Guid.NewGuid()}";

        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();

        builder.Services.AddApiVersioning(options => options.ApiVersionReader = new UrlSegmentApiVersionReader());
        builder.Services
            .AddSingleton(new Mock<IBus>().Object)
            .AddSingleton(new ConfiguredTransport("rabbitmq", "."))
            .AddSingleton(new ConfiguredTransport("rabbitmq", "second"))
            .AddSingleton<IEventSubscriptionPolicy, EventSubscriptionPolicy>()
            .AddScoped<IEventSubscriptionQuery, EventSubscriptionQuery>()
            .AddScoped<IEventSubscriptionRepository, EventSubscriptionRepository>()
            .AddDbContext<AccessDbContext>(options => options.UseInMemoryDatabase(databaseName))
            .AddMediator()
            .AddParticipantsFrom(typeof(RegisterEventSubscriptionsParticipant).Assembly);
        builder.Services.AddOptions<AccessOptions>();
        builder.Services.AddOptions<HopperOptions>().Configure(options =>
        {
            options.Inbox.WorkTransportUri = new("rabbitmq://./access-webapi-inbox-work");
            options.Inbox.DeferredTransportUri = new("rabbitmq://./access-webapi-inbox-deferred");
            options.Inbox.ErrorTransportUri = new("rabbitmq://./shuttle-error");
            options.Outbox.WorkTransportUri = new("rabbitmq://./access-webapi-outbox-work");
            options.MessageRoutes.Add(new() { Uri = "rabbitmq://./access-server-inbox-work" });
        });
        builder.Services.AddAccessAuthorization().UseSessionResolver<FixtureSessionResolver>();

        _app = builder.Build();
        _app.UseAuthentication();
        _app.UseAccessAuthorization();
        _app.MapSubscriptionEndpoints(_app.NewApiVersionSet().HasApiVersion(new(1, 0)).Build());

        await UsingDbContextAsync(async dbContext =>
        {
            dbContext.Identities.AddRange(Sessions.Values.Select(session => new SqlServer.Models.Identity { Id = session.IdentityId, Name = session.IdentityName }));

            await dbContext.SaveChangesAsync();
        });

        await _app.StartAsync();
    }

    [TearDown]
    public async Task TearDown()
    {
        await _app.DisposeAsync();
    }

    [Test]
    public async Task Should_only_add_what_has_not_been_registered_yet()
    {
        await RegisterAsync("application", HttpStatusCode.OK, Inbox, Revoked);

        var first = (await SearchAsync("application")).Single();

        Assert.That(first.MessageType, Is.EqualTo(Revoked));
        Assert.That(first.InboxWorkTransportUri, Is.EqualTo(Inbox));
        Assert.That(first.IdentityName, Is.EqualTo("application"));

        await RegisterAsync("application", HttpStatusCode.OK, Inbox, Revoked, Granted, Granted);

        var subscriptions = await SearchAsync("application");

        Assert.That(subscriptions.Select(item => item.MessageType), Is.EquivalentTo(new[] { Revoked, Granted }));
        Assert.That(subscriptions.Single(item => item.MessageType == Revoked).Id, Is.EqualTo(first.Id));
    }

    [Test]
    public async Task Should_not_let_another_application_use_or_see_the_inbox()
    {
        await RegisterAsync("application", HttpStatusCode.OK, Inbox, Revoked);
        await RegisterAsync("other-application", HttpStatusCode.Conflict, Inbox, Granted);
        await RegisterAsync("other-application", HttpStatusCode.Conflict, "RabbitMQ://./sample-work", Granted);
        await RegisterAsync("other-application", HttpStatusCode.OK, "rabbitmq://./other-work", Revoked);

        Assert.That((await SearchAsync("other-application")).Single().InboxWorkTransportUri, Is.EqualTo("rabbitmq://./other-work"));
        Assert.That(await SearchAsync("viewer"), Has.Count.EqualTo(2));

        var response = await GetClient("other-application").SearchAsync(new() { IdentityId = Sessions["application"].IdentityId });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [TestCase("Shuttle.Access.Messages.v1.SetPassword")]
    [TestCase("Shuttle.Access.Messages.v1.IdentityRegistered")]
    [TestCase("")]
    public async Task Should_refuse_anything_but_the_available_events(string messageType)
    {
        await RegisterAsync("application", HttpStatusCode.BadRequest, Inbox, Revoked, messageType);

        Assert.That(await SearchAsync("viewer"), Is.Empty);
    }

    [Test]
    public async Task Should_require_a_message_type()
    {
        await RegisterAsync("application", HttpStatusCode.BadRequest, Inbox);
    }

    [TestCase("")]
    [TestCase("sample-work")]
    [TestCase("rabbitmq://./")]
    [TestCase("rabbitmq://./sample/work")]
    [TestCase("rabbitmq://user:password@./sample-work")]
    [TestCase("rabbitmq://./sample-work?name=value")]
    [TestCase("rabbitmq://./sample%2Dwork")]
    [TestCase("rabbitmq://./sample-work\n")]
    [TestCase("rabbitmq://unknown/sample-work")]
    [TestCase("azuresq://azure/sample-work")]
    [TestCase("https://example.com/sample-work")]
    [TestCase("rabbitmq://./access-webapi-inbox-work")]
    [TestCase("rabbitmq://./access-webapi-inbox-deferred")]
    [TestCase("rabbitmq://./shuttle-error")]
    [TestCase("rabbitmq://./access-webapi-outbox-work")]
    [TestCase("rabbitmq://./access-server-inbox-work")]
    [TestCase("rabbitmq://second/Access-Server-Inbox-Work")]
    public async Task Should_refuse_an_address_to_which_nothing_may_be_sent(string uri)
    {
        await RegisterAsync("application", HttpStatusCode.BadRequest, uri, Revoked);

        Assert.That(await SearchAsync("viewer"), Is.Empty);
    }

    [TestCase(null, HttpStatusCode.Unauthorized)]
    [TestCase("tenant-administrator", HttpStatusCode.Forbidden)]
    [TestCase("other-permission", HttpStatusCode.Forbidden)]
    [TestCase("viewer", HttpStatusCode.Forbidden)]
    [TestCase("manager", HttpStatusCode.Forbidden)]
    public async Task Should_require_the_permission_to_register_in_the_system_tenant(string? sessionName, HttpStatusCode expected)
    {
        await RegisterAsync(sessionName, expected, Inbox, Revoked);
    }

    [TestCase(null, HttpStatusCode.Unauthorized)]
    [TestCase("tenant-administrator", HttpStatusCode.Forbidden)]
    [TestCase("other-permission", HttpStatusCode.Forbidden)]
    [TestCase("manager", HttpStatusCode.Forbidden)]
    public async Task Should_require_a_permission_to_view(string? sessionName, HttpStatusCode expected)
    {
        Assert.That((await GetClient(sessionName).SearchAsync(new())).StatusCode, Is.EqualTo(expected));
    }

    [Test]
    public async Task Should_only_remove_subscriptions_of_the_application_itself_unless_managing()
    {
        await RegisterAsync("application", HttpStatusCode.OK, Inbox, Revoked, Granted);

        var ids = (await SearchAsync("application")).Select(item => item.Id).ToList();

        Assert.That((await GetClient("other-application").DeleteAsync(ids[0])).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That((await GetClient("viewer").DeleteAsync(ids[0])).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That((await GetClient("tenant-administrator").DeleteAsync(ids[0])).StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(await SearchAsync("application"), Has.Count.EqualTo(2));

        Assert.That((await GetClient("application").DeleteAsync(ids[0])).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await GetClient("manager").DeleteAsync(ids[1])).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await GetClient("manager").DeleteAsync(ids[1])).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await SearchAsync("application"), Is.Empty);
    }

    [Test]
    public async Task Should_publish_to_the_registered_inboxes_as_well_as_to_those_of_shuttle_access_itself()
    {
        await RegisterAsync("application", HttpStatusCode.OK, Inbox, Revoked);
        await RegisterAsync("other-application", HttpStatusCode.OK, "rabbitmq://./other-work", Revoked, Granted);

        var own = new Mock<ISubscriptionQuery>();

        own.Setup(m => m.GetSubscribedUrisAsync(Revoked, It.IsAny<CancellationToken>())).ReturnsAsync(["rabbitmq://./own-work", Inbox]);
        own.Setup(m => m.GetSubscribedUrisAsync(Granted, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var query = new AccessSubscriptionQuery(own.Object, _app.Services.GetRequiredService<IServiceScopeFactory>());

        Assert.That(await query.GetSubscribedUrisAsync(Revoked), Is.EquivalentTo(new[] { "rabbitmq://./own-work", Inbox, "rabbitmq://./other-work" }));
        Assert.That(await query.GetSubscribedUrisAsync(Granted), Is.EquivalentTo(new[] { "rabbitmq://./other-work" }));
    }

    [Test]
    public async Task Should_stop_publishing_and_release_the_inbox_when_the_identity_has_been_removed()
    {
        await RegisterAsync("application", HttpStatusCode.OK, Inbox, Revoked);

        await UsingDbContextAsync(async dbContext =>
        {
            dbContext.Identities.Remove(await dbContext.Identities.SingleAsync(item => item.Id == Sessions["application"].IdentityId));

            await dbContext.SaveChangesAsync();
        });

        var own = new Mock<ISubscriptionQuery>();

        own.Setup(m => m.GetSubscribedUrisAsync(Revoked, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var query = new AccessSubscriptionQuery(own.Object, _app.Services.GetRequiredService<IServiceScopeFactory>());

        Assert.That(await query.GetSubscribedUrisAsync(Revoked), Is.Empty);
        Assert.That((await SearchAsync("viewer")).Single().IdentityName, Is.Empty);

        await RegisterAsync("other-application", HttpStatusCode.OK, Inbox, Revoked);

        Assert.That((await SearchAsync("viewer")).Single().IdentityName, Is.EqualTo("other-application"));
        Assert.That(await query.GetSubscribedUrisAsync(Revoked), Is.EquivalentTo(new[] { Inbox }));
    }

    private ISubscriptionsApi GetClient(string? sessionName)
    {
        var httpClient = new HttpClient { BaseAddress = new(_app.Urls.First()) };

        if (sessionName != null)
        {
            httpClient.DefaultRequestHeaders.Authorization = new("Fixture", sessionName);
        }

        return new AccessClient(httpClient).Subscriptions;
    }

    private async Task RegisterAsync(string? sessionName, HttpStatusCode expected, string uri, params string[] messageTypes)
    {
        var response = await GetClient(sessionName).RegisterAsync(new() { InboxWorkTransportUri = uri, MessageTypes = [.. messageTypes] });

        Assert.That(response.StatusCode, Is.EqualTo(expected), (response.Error as Refit.ApiException)?.Content ?? response.Error?.Message);
    }

    private async Task<List<Shuttle.Access.WebApi.Contracts.v1.Subscription>> SearchAsync(string sessionName)
    {
        var response = await GetClient(sessionName).SearchAsync(new());

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        return response.Content!;
    }

    private async Task UsingDbContextAsync(Func<AccessDbContext, Task> action)
    {
        using var scope = _app.Services.CreateScope();

        await action(scope.ServiceProvider.GetRequiredService<AccessDbContext>());
    }

    private class FixtureSessionResolver : ISessionResolver
    {
        public Task<SessionResolutionResult> ResolveAsync(HttpContext httpContext, CancellationToken cancellationToken = default)
        {
            var name = httpContext.Request.Headers.Authorization.FirstOrDefault()?.Split(' ').Last();

            return Task.FromResult(name != null && Sessions.TryGetValue(name, out var session)
                ? SessionResolutionResult.Authenticated(session, session.Permissions.Single().TenantId, Guid.NewGuid())
                : SessionResolutionResult.None);
        }
    }
}
