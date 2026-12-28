using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using NUnit.Framework;
using Shuttle.Access.AspNetCore;
using Shuttle.Access.Messages.v1;
using Shuttle.Access.RestClient;
using Shuttle.Access.TenantAccess;
using Shuttle.Hopper;

namespace Shuttle.Access.Tests.TenantAccess;

/// <summary>
///     Uses the actual REST client with a stand-in for the server.
/// </summary>
[TestFixture]
public class TenantAccessClientFixture
{
    private const string Inbox = "azuresq://azure/sample-work";

    private static readonly string[] MessageTypes = [typeof(TenantAccessRevoked).FullName!];

    private readonly List<(string Path, string Content)> _requests = [];

    private static readonly IOptions<TenantAccessApplicationOptions> Options = Microsoft.Extensions.Options.Options.Create(new TenantAccessApplicationOptions
    {
        Application = "sample",
        Scopes = [new() { Name = "sample://employees", Description = "Employees" }]
    });

    [SetUp]
    public void SetUp()
    {
        _requests.Clear();
    }

    [Test]
    public async Task Should_only_accept_a_decision_that_was_made_async()
    {
        var client = GetClient(HttpStatusCode.OK, """{"logId":"0f6c9a52-9d0c-4a52-8a51-0d3c1b7e2a10","isAllowed":true,"outcome":1,"outcomeName":"Allowed"}""");

        Assert.That((await client.AuthorizeAsync(new())).IsAllowed, Is.True);

        foreach (var (statusCode, content) in new[]
                 {
                     (HttpStatusCode.OK, ""), (HttpStatusCode.OK, "null"), (HttpStatusCode.OK, "<html>"), (HttpStatusCode.BadRequest, "\"invalid\""), (HttpStatusCode.Unauthorized, ""),
                     (HttpStatusCode.Forbidden, ""), (HttpStatusCode.Forbidden, """{"detail":"The scopes have not been registered."}"""), (HttpStatusCode.NotFound, ""), (HttpStatusCode.InternalServerError, """{"isAllowed":true}""")
                 })
        {
            await Assert.ThrowsAsync<TenantAccessUnavailableException>(() => GetClient(statusCode, content).AuthorizeAsync(new()), $"{statusCode}: {content}");
        }

        // cannot be reached, takes too long, or there is no token
        foreach (var exception in new Exception[] { new HttpRequestException("unreachable"), new TaskCanceledException("timeout"), new InvalidOperationException("no token") })
        {
            await Assert.ThrowsAsync<TenantAccessUnavailableException>(() => GetClient(() => throw exception).AuthorizeAsync(new()), exception.Message);
        }
    }

    [Test]
    public async Task Should_not_turn_a_cancelled_request_into_a_failure_async()
    {
        await Assert.CatchAsync<OperationCanceledException>(() => GetClient(HttpStatusCode.OK, "").AuthorizeAsync(new(), new(true)));
    }

    [TestCase(HttpStatusCode.BadRequest, "\"The duration is not valid.\"", 400, "The duration is not valid.")]
    [TestCase(HttpStatusCode.Conflict, "\"It has been decided on.\"", 409, "It has been decided on.")]
    [TestCase(HttpStatusCode.Forbidden, """{"title":"Forbidden","detail":"Not a member."}""", 403, "Not a member.")]
    public async Task Should_explain_why_a_change_was_not_accepted_async(HttpStatusCode statusCode, string content, int expected, string message)
    {
        var exception = await Assert.ThrowsAsync<TenantAccessRejectedException>(() => GetClient(statusCode, content).GrantAsync(new()));

        Assert.That(exception!.StatusCode, Is.EqualTo(expected));
        Assert.That(exception.Message, Is.EqualTo(message));
    }

    [Test]
    public async Task Should_not_blame_the_user_when_the_application_has_no_permission_async()
    {
        await Assert.ThrowsAsync<TenantAccessUnavailableException>(() => GetClient(HttpStatusCode.Forbidden, "").GrantAsync(new()));
        await Assert.ThrowsAsync<TenantAccessUnavailableException>(() => GetClient(HttpStatusCode.Unauthorized, "").RevokeAsync(Guid.NewGuid(), Guid.NewGuid()));
    }

    [Test]
    public async Task Should_only_find_the_grants_of_the_application_async()
    {
        Assert.That(await GetClient(HttpStatusCode.OK, """{"application":"sample"}""").FindAsync(Guid.NewGuid(), true), Is.Not.Null);
        Assert.That(await GetClient(HttpStatusCode.OK, """{"application":"other"}""").FindAsync(Guid.NewGuid(), true), Is.Null);
        Assert.That(await GetClient(HttpStatusCode.NotFound, "").FindAsync(Guid.NewGuid(), true), Is.Null);
        await Assert.ThrowsAsync<TenantAccessUnavailableException>(() => GetClient(HttpStatusCode.InternalServerError, "").FindAsync(Guid.NewGuid(), true));

        _requests.Clear();

        await GetClient(HttpStatusCode.OK, "[]").SearchAsync(new() { Application = "other" });
        await GetClient(HttpStatusCode.OK, "[]").SearchLogAsync(new() { Application = "other" });

        Assert.That(_requests, Has.Count.EqualTo(2));
        Assert.That(_requests.Select(item => item.Content), Is.All.Contain("\"application\":\"sample\""));
    }

    [Test]
    public async Task Should_register_the_scopes_and_the_subscription_async()
    {
        await GetClient(HttpStatusCode.OK, "").RegisterScopesAsync();
        await GetClient(HttpStatusCode.OK, "").RegisterSubscriptionAsync(Inbox, MessageTypes);

        Assert.That(_requests[0].Path, Is.EqualTo("/v1/tenant-access-scopes"));
        Assert.That(_requests[0].Content, Does.Contain("\"sample://employees\""));
        Assert.That(_requests[1].Path, Is.EqualTo("/v1/subscriptions"));
        Assert.That(_requests[1].Content, Does.Contain($"\"inboxWorkTransportUri\":\"{Inbox}\""));
        Assert.That(_requests[1].Content, Does.Contain("\"messageTypes\":[\"Shuttle.Access.Messages.v1.TenantAccessRevoked\"]"));

        // e.g. without the permission, or when the inbox belongs to another identity
        await Assert.ThrowsAsync<TenantAccessUnavailableException>(() => GetClient(HttpStatusCode.Forbidden, "").RegisterSubscriptionAsync(Inbox, MessageTypes));
        await Assert.ThrowsAsync<TenantAccessUnavailableException>(() => GetClient(HttpStatusCode.Conflict, "\"registered\"").RegisterSubscriptionAsync(Inbox, MessageTypes));
    }

    // the one may not wait for the other
    [TestCase(3, 1)]
    [TestCase(1, 3)]
    [TestCase(2, 0)]
    public async Task Should_register_in_the_background_until_it_is_accepted_async(int scopeAttempts, int subscriptionAttempts)
    {
        var scopes = 0;
        var subscriptions = 0;
        var client = new Mock<ITenantAccessClient>();

        client.Setup(m => m.RegisterScopesAsync(It.IsAny<CancellationToken>())).Returns(() => ++scopes < scopeAttempts ? throw new TenantAccessUnavailableException() : Task.CompletedTask);
        client.Setup(m => m.RegisterSubscriptionAsync(Inbox, MessageTypes, It.IsAny<CancellationToken>())).Returns(() => ++subscriptions < subscriptionAttempts ? throw new TenantAccessUnavailableException() : Task.CompletedTask);

        await using var services = new ServiceCollection().AddScoped(_ => client.Object).BuildServiceProvider();

        // without message types there is no subscription, and no inbox is needed
        var options = new TenantAccessApplicationOptions { MessageTypes = subscriptionAttempts == 0 ? [] : [..MessageTypes] };
        var hopperOptions = new HopperOptions();

        if (subscriptionAttempts > 0)
        {
            hopperOptions.Inbox.WorkTransportUri = new(Inbox);
        }

        using var service = new TenantAccessRegistrationHostedService(NullLogger<TenantAccessRegistrationHostedService>.Instance, services.GetRequiredService<IServiceScopeFactory>(), Microsoft.Extensions.Options.Options.Create(options), Microsoft.Extensions.Options.Options.Create(hopperOptions), new ImpatientTimeProvider());

        // the application starts regardless
        await service.StartAsync(CancellationToken.None);

        await service.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.That(scopes, Is.EqualTo(scopeAttempts));
        Assert.That(subscriptions, Is.EqualTo(subscriptionAttempts));
    }

    [TestCase("", "sample://area", "Area", false)]
    [TestCase("sample", "", "Area", false)]
    [TestCase("sample", "other://area", "Area", false)]
    [TestCase("sample", "sample://", "Area", false)]
    [TestCase("sample", "sample://Area", "Area", false)]
    [TestCase("sample", "sample://area", "", false)]
    [TestCase("sample", "sample://area", "Area", true)]
    public void Should_only_accept_the_scopes_of_the_application(string application, string scope, string description, bool isValid)
    {
        var options = new TenantAccessApplicationOptions { Application = application, Scopes = [new() { Name = scope, Description = description }] };

        Assert.That(new TenantAccessApplicationOptionsValidator().Validate(null, options).Succeeded, Is.EqualTo(isValid));

        options.Scopes = [];

        Assert.That(new TenantAccessApplicationOptionsValidator().Validate(null, options).Succeeded, Is.False);
    }

    [Test]
    public void Should_be_able_to_resolve_everything_that_is_registered()
    {
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddScoped<ISessionContext, SessionContext>();
        services.AddAccessClient(options => options.BaseAddress = "http://localhost").UseBearerAuthenticationProvider(options => options.GetBearerAuthenticationContextAsync = (_, _) => Task.FromResult(new BearerAuthenticationContext("token")));
        services
            .AddTenantAccess(options =>
            {
                options.Application = "sample";
                options.Scopes = Options.Value.Scopes;
            })
            .UseEmergencyAccess<FixtureAlertService>();

        using var serviceProvider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = serviceProvider.CreateScope();

        Assert.That(scope.ServiceProvider.GetRequiredService<ITenantAccessResolver>(), Is.TypeOf<TenantAccessResolver>());
        Assert.That(scope.ServiceProvider.GetRequiredService<ITenantAccessEmergencyService>(), Is.TypeOf<TenantAccessEmergencyService>());
        Assert.That(serviceProvider.GetRequiredService<IOptions<TenantAccessApplicationOptions>>().Value.Mode, Is.EqualTo(TenantAccessMode.Enforced));
    }

    private TenantAccessClient GetClient(HttpStatusCode statusCode, string content)
    {
        return GetClient(() => new(statusCode) { Content = new StringContent(content, Encoding.UTF8, content.StartsWith('<') ? "text/html" : "application/json") });
    }

    private TenantAccessClient GetClient(Func<HttpResponseMessage> getResponse)
    {
        return new(NullLogger<TenantAccessClient>.Instance, new AccessClient(new(new Handler(_requests, getResponse)) { BaseAddress = new("http://localhost") }), Options);
    }

    private class FixtureAlertService : ITenantAccessAlertService
    {
        public Task SendAsync(WebApi.Contracts.v1.TenantAccessGrant tenantAccessGrant, TenantAccessAlert alert, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }

    // Waits for a millisecond regardless of the time that is asked for.
    private class ImpatientTimeProvider : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            return System.CreateTimer(callback, state, TimeSpan.FromMilliseconds(1), period);
        }
    }

    private class Handler(List<(string Path, string Content)> requests, Func<HttpResponseMessage> getResponse) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            requests.Add((request.RequestUri!.AbsolutePath, request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken)));

            var response = getResponse();

            response.RequestMessage = request;

            return response;
        }
    }
}
