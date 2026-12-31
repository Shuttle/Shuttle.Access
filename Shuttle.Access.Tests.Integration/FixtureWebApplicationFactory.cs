using Microsoft.AspNetCore.Mvc.Testing;
using Moq;
using Shuttle.Access.AspNetCore;
using Shuttle.Access.Hosting;
using Shuttle.Access.WebApi;
using Shuttle.Mediator;
using Shuttle.Hopper;
using Shuttle.OAuth;
using Shuttle.Recall;
using Shuttle.Recall.SqlServer.Storage;

namespace Shuttle.Access.Tests.Integration;

/// <param name="webHostBuilder">Further configures the web host.</param>
/// <param name="useMessaging">Dispatches through the Hopper bus (eventual consistency) rather than directly to participants.</param>
/// <param name="tenantId">The tenant of the stubbed session.</param>
/// <param name="useAccessSessionResolver">
///     Uses the real <see cref="AccessSessionResolver" /> (backed by the <see cref="SessionQuery" /> and
///     <see cref="Mediator" /> mocks) instead of a stub that authenticates any `Authorization` header.
/// </param>
/// <param name="configureServices">Further configures the services, after the mocks have been registered.</param>
/// <param name="permission">The only permission of the stubbed session, in its tenant; every permission by default.</param>
public class FixtureWebApplicationFactory(Action<IWebHostBuilder>? webHostBuilder = null, bool useMessaging = true, Guid? tenantId = null, bool useAccessSessionResolver = false, Action<IServiceCollection>? configureServices = null, string permission = "*") : WebApplicationFactory<Program>
{
    public Mock<IClientQuery> ClientQuery { get; } = new();
    public Mock<IIdentityQuery> IdentityQuery { get; } = new();
    public Mock<IMediator> Mediator { get; } = new();
    public Mock<IOAuthGrantRepository> OAuthGrantRepository { get; } = new();
    public Mock<IPermissionQuery> PermissionQuery { get; } = new();
    public Mock<IRoleQuery> RoleQuery { get; } = new();
    public Mock<IBus> Bus { get; } = new();
    public Mock<ISessionQuery> SessionQuery { get; } = new();

    // every tenant is known unless a fixture sets up otherwise
    public Mock<ITenantQuery> TenantQuery { get; } = CreateTenantQuery();

    private static Mock<ITenantQuery> CreateTenantQuery()
    {
        var tenantQuery = new Mock<ITenantQuery>();

        tenantQuery.Setup(m => m.CountAsync(It.IsAny<Query.Tenant.Specification>(), It.IsAny<CancellationToken>())).ReturnsAsync(1);

        return tenantQuery;
    }

    protected override void ConfigureClient(HttpClient client)
    {
        client.DefaultRequestHeaders.Authorization = new("Shuttle.Access", $"token={Guid.NewGuid():D}");

        base.ConfigureClient(client);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);

        builder.UseSetting(WebHostDefaults.HostingStartupAssembliesKey, string.Empty);

        webHostBuilder?.Invoke(builder);

        var accessOptions = new AccessOptions();
        var resolvedTenantId = tenantId ?? accessOptions.SystemTenantId;

        var session = new Query.Session
        {
            IdentityId = Guid.NewGuid(),
            IdentityName = "identity-name",
            Permissions = [new() { Id = Guid.NewGuid(), Name = permission, TenantId = resolvedTenantId }],
            DateRegistered = DateTimeOffset.UtcNow,
            ExpiryDate = DateTimeOffset.UtcNow.Add(TimeSpan.FromHours(1)),
        };

        builder.ConfigureServices(services =>
        {
            services.AddOptions<SqlServerStorageOptions>().Configure(options =>
            {
                options.ConfigureDatabase = false;
            });

            // The key repository is not used by these fixtures, so a secret is not required.  One is not configured here
            // since it would be compared to, or stored as, the secret of the database that is being used.
            foreach (var descriptor in services.Where(item => item.ImplementationType == typeof(IdKeySecretOptionsValidator)).ToList())
            {
                services.Remove(descriptor);
            }

            // Most fixtures exercise the WebApi -> Hopper bus contract specifically, so messaging defaults on;
            // pass useMessaging: false to instead exercise the direct-to-participant dispatch path (i.e. immediate
            // consistency enabled, per MessageDispatcher).
            services.PostConfigure<RecallOptions>(options => options.EventProcessing.ImmediateConsistency.Enabled = !useMessaging);

            services.AddSingleton(new Mock<ISubscriptionService>().Object);
            services.AddSingleton(OAuthGrantRepository.Object);
            services.AddSingleton(ClientQuery.Object);
            services.AddSingleton(IdentityQuery.Object);
            services.AddSingleton(Mediator.Object);
            services.AddSingleton(PermissionQuery.Object);
            services.AddSingleton(RoleQuery.Object);
            services.AddSingleton(SessionQuery.Object);
            services.AddSingleton(TenantQuery.Object);
            services.AddSingleton(Bus.Object);

            // Credential validation is covered by `AccessSessionResolverFixture`.  These fixtures exercise the
            // endpoints, so the resolver is stubbed — but it still honours the presence of an `Authorization` header
            // so that removing it genuinely yields no session.
            if (!useAccessSessionResolver)
            {
                services.AddScoped<ISessionResolver>(_ => new FixtureSessionResolver(session, resolvedTenantId));
            }

            configureServices?.Invoke(services);
        });
    }

    private class FixtureSessionResolver(Query.Session session, Guid tenantId) : ISessionResolver
    {
        public Task<SessionResolutionResult> ResolveAsync(HttpContext httpContext, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(string.IsNullOrWhiteSpace(httpContext.Request.Headers.Authorization.FirstOrDefault())
                ? SessionResolutionResult.None
                : SessionResolutionResult.Authenticated(session, tenantId, Guid.NewGuid()));
        }
    }
}
