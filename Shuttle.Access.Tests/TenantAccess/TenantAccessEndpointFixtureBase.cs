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
using Shuttle.Access.RestClient;
using Shuttle.Access.RestClient.v1;
using Shuttle.Access.SqlServer;
using Shuttle.Access.WebApi;
using Shuttle.Hopper;
using Shuttle.Mediator;
using Shuttle.Recall;
using Shuttle.Recall.SqlServer.Storage;
using Contracts = Shuttle.Access.WebApi.Contracts.v1;

namespace Shuttle.Access.Tests.TenantAccess;

/// <summary>
///     Calls the endpoints with the REST client, over HTTP on the loopback address, with the real authorization, mediator,
///     participants, projection and queries.  Only the event store and the database are in memory.
/// </summary>
public abstract class TenantAccessEndpointFixtureBase
{
    protected const string Employees = "sample://employees";
    protected const string Audit = "sample://audit";

    protected static readonly Guid SystemTenantId = new AccessOptions().SystemTenantId;
    protected static readonly Guid TenantId = Guid.NewGuid();
    protected static readonly Guid OtherTenantId = Guid.NewGuid();
    protected static readonly Guid InactiveTenantId = Guid.NewGuid();

    // people
    protected static readonly Guid AdministratorId = Guid.NewGuid();
    protected static readonly Guid OtherAdministratorId = Guid.NewGuid();
    protected static readonly Guid SupportId = Guid.NewGuid();
    protected static readonly Guid OtherSupportId = Guid.NewGuid();
    protected static readonly Guid ReviewerId = Guid.NewGuid();
    protected static readonly Guid SupportAdministratorId = Guid.NewGuid();
    protected static readonly Guid SupportByRoleId = Guid.NewGuid();

    private static readonly Dictionary<string, Query.Session> Sessions = new[]
    {
        GetSession("application", SystemTenantId, AccessPermissions.TenantAccessGrants.Delegate),
        GetSession("other-application", SystemTenantId, AccessPermissions.TenantAccessGrants.Delegate),
        GetSession("tenant-administrator", TenantId, AccessPermissions.Administrator),
        GetSession("viewer", SystemTenantId, AccessPermissions.TenantAccessGrants.View),
        GetSession("manager", SystemTenantId, AccessPermissions.TenantAccessGrants.Manage, SupportId)
    }.ToDictionary(item => item.IdentityName);

    protected WebApplication App { get; private set; } = null!;
    protected FixtureTimeProvider Clock { get; private set; } = null!;
    protected bool IsLogFailing { get; set; }

    private static Query.Session GetSession(string name, Guid tenantId, string permission, Guid? identityId = null)
    {
        return new()
        {
            Id = Guid.NewGuid(),
            IdentityId = identityId ?? Guid.NewGuid(),
            IdentityName = name,
            Permissions = [new() { Id = Guid.NewGuid(), Name = permission, TenantId = tenantId }],
            ExpiryDate = DateTimeOffset.UtcNow.AddHours(1)
        };
    }

    [SetUp]
    public async Task SetUp()
    {
        IsLogFailing = false;
        Clock = new(new(2026, 12, 7, 8, 0, 0, TimeSpan.Zero));

        var builder = WebApplication.CreateSlimBuilder();
        var databaseName = $"{Guid.NewGuid()}";

        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();

        var bus = new Mock<IBus>();

        bus.SetReturnsDefault(Task.FromResult<IEnumerable<Shuttle.Hopper.TransportMessage>>([]));

        builder.Services.AddApiVersioning(options => options.ApiVersionReader = new UrlSegmentApiVersionReader());
        builder.Services
            .AddSingleton<TimeProvider>(Clock)
            .AddSingleton(bus.Object)
            .AddSingleton<FixtureEventStore>()
            .AddSingleton<IIdKeyRepository, FixtureIdKeyRepository>()
            .AddScoped<IEventStore, ProjectingEventStore>()
            .AddScoped<ITenantAccessGrantQuery, TenantAccessGrantQuery>()
            .AddScoped<ITenantAccessLogQuery, TenantAccessLogQuery>()
            .AddScoped<TenantAccessLogRepository>()
            .AddScoped<ITenantAccessLogRepository>(serviceProvider => IsLogFailing ? new FailingTenantAccessLogRepository() : serviceProvider.GetRequiredService<TenantAccessLogRepository>())
            .AddScoped<ITenantAccessScopeQuery, TenantAccessScopeQuery>()
            .AddScoped<ITenantQuery, TenantQuery>()
            .AddScoped<IIdentityQuery, IdentityQuery>()
            .AddDbContext<AccessDbContext>(options => options.UseInMemoryDatabase(databaseName))
            .AddMediator()
            .AddParticipantsFrom(typeof(TenantAccessGrantParticipant).Assembly);
        builder.Services.AddOptions<AccessOptions>();
        builder.Services.AddAccessAuthorization().UseSessionResolver<FixtureSessionResolver>();

        App = builder.Build();
        App.UseAuthentication();
        App.UseAccessAuthorization();

        var versionSet = App.NewApiVersionSet().HasApiVersion(new(1, 0)).Build();

        App.MapTenantAccessEndpoints(versionSet);
        App.MapTenantAccessLogEndpoints(versionSet);

        using (var scope = App.Services.CreateScope())
        {
            var dbContext = scope.ServiceProvider.GetRequiredService<AccessDbContext>();

            dbContext.Tenants.AddRange(
                new() { Id = SystemTenantId, Name = "System", Status = (int)TenantStatus.Active },
                new() { Id = TenantId, Name = "Tenant", Status = (int)TenantStatus.Active },
                new() { Id = OtherTenantId, Name = "Other", Status = (int)TenantStatus.Active },
                new() { Id = InactiveTenantId, Name = "Inactive", Status = (int)TenantStatus.Disabled });

            AddIdentity(dbContext, AdministratorId, "administrator", TenantId);
            AddIdentity(dbContext, OtherAdministratorId, "other-administrator", OtherTenantId);
            AddIdentity(dbContext, SupportId, "support", SystemTenantId);
            AddIdentity(dbContext, OtherSupportId, "other-support", SystemTenantId);
            AddIdentity(dbContext, ReviewerId, "reviewer", SystemTenantId);
            AddIdentity(dbContext, SupportAdministratorId, "support-administrator", TenantId, SystemTenantId);
            AddIdentity(dbContext, SupportByRoleId, "support-by-role", TenantId);

            var role = new SqlServer.Models.Role { Id = Guid.NewGuid(), Name = "Support", TenantId = SystemTenantId };

            dbContext.Roles.Add(role);
            dbContext.IdentityRoles.Add(new() { IdentityId = SupportByRoleId, RoleId = role.Id, TenantId = SystemTenantId });

            await dbContext.SaveChangesAsync();
        }

        await App.StartAsync();

        var response = await GetClient("application").RegisterScopesAsync(new()
        {
            Scopes =
            [
                new() { Name = Employees, Description = "Employees", IsWriteAvailable = true },
                new() { Name = Audit, Description = "Audit" }
            ]
        });

        AssertStatus(response, HttpStatusCode.OK);
    }

    [TearDown]
    public async Task TearDown()
    {
        await App.DisposeAsync();
    }

    private static void AddIdentity(AccessDbContext dbContext, Guid id, string name, params Guid[] tenantIds)
    {
        dbContext.Identities.Add(new() { Id = id, Name = name });
        dbContext.IdentityTenants.AddRange(tenantIds.Select(tenantId => new SqlServer.Models.IdentityTenant { IdentityId = id, TenantId = tenantId }));
    }

    protected ITenantAccessApi GetClient(string? sessionName)
    {
        var httpClient = new HttpClient { BaseAddress = new(App.Urls.First()) };

        if (sessionName != null)
        {
            httpClient.DefaultRequestHeaders.Authorization = new("Fixture", sessionName);
        }

        return new AccessClient(httpClient).TenantAccess;
    }

    protected static T Get<T>(Guid identityId, Guid? tenantId = null, string scope = Employees, bool isWriteAllowed = false, int durationHours = 24) where T : Contracts.GrantTenantAccess, new()
    {
        return new()
        {
            IdentityId = identityId,
            TenantId = tenantId ?? TenantId,
            TicketReference = "TEST-1",
            Reason = "reason",
            Scopes = [scope],
            IsWriteAllowed = isWriteAllowed,
            DurationHours = durationHours
        };
    }

    protected async Task<Guid> RequestAsync()
    {
        var response = await GetClient("application").RequestAsync(Get<Contracts.RequestTenantAccess>(SupportId, isWriteAllowed: true));

        AssertStatus(response, HttpStatusCode.OK);

        return response.Content!.Id;
    }

    protected async Task<Guid> RequestEmergencyAsync(string? legalBasis = null, string? legalBasisConfirmedBy = null)
    {
        var message = Get<Contracts.RequestEmergencyTenantAccess>(SupportId, durationHours: 4);

        message.Category = (int)EmergencyAccessCategory.Security;
        message.LegalBasis = legalBasis;
        message.LegalBasisConfirmedBy = legalBasisConfirmedBy;

        var response = await GetClient("application").RequestEmergencyAsync(message);

        AssertStatus(response, HttpStatusCode.OK);

        return response.Content!.Id;
    }

    protected async Task<Contracts.TenantAccessGrant> GetGrantAsync(Guid id, bool shouldIncludeInternal = false)
    {
        var response = await GetClient("application").GetAsync(id, shouldIncludeInternal);

        AssertStatus(response, HttpStatusCode.OK);

        return response.Content!;
    }

    protected static void AssertStatus(IApiResponse response, HttpStatusCode expected)
    {
        Assert.That(response.StatusCode, Is.EqualTo(expected), (response.Error as Refit.ApiException)?.Content ?? response.Error?.Message);
    }

    protected static Contracts.TenantAccessGrantDecision By(Guid? identityId)
    {
        return new() { IdentityId = identityId };
    }

    private class FailingTenantAccessLogRepository : ITenantAccessLogRepository
    {
        public Task AddAsync(TenantAccessLogEntry entry, CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException("The log is not available.");
        }

        public Task AddRecordsAsync(Guid id, IReadOnlyCollection<Guid> recordIds, CancellationToken cancellationToken = default)
        {
            throw new InvalidOperationException("The log is not available.");
        }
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
