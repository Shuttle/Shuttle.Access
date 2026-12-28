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
[TestFixture]
public class TenantAccessEndpointFixture
{
    private const string Employees = "sample://employees";
    private const string Audit = "sample://audit";

    private static readonly Guid SystemTenantId = new AccessOptions().SystemTenantId;
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid OtherTenantId = Guid.NewGuid();
    private static readonly Guid InactiveTenantId = Guid.NewGuid();

    // people
    private static readonly Guid AdministratorId = Guid.NewGuid();
    private static readonly Guid OtherAdministratorId = Guid.NewGuid();
    private static readonly Guid SupportId = Guid.NewGuid();
    private static readonly Guid OtherSupportId = Guid.NewGuid();
    private static readonly Guid ReviewerId = Guid.NewGuid();
    private static readonly Guid SupportAdministratorId = Guid.NewGuid();
    private static readonly Guid SupportByRoleId = Guid.NewGuid();

    private static readonly Dictionary<string, Query.Session> Sessions = new[]
    {
        GetSession("application", SystemTenantId, AccessPermissions.TenantAccessGrants.Delegate),
        GetSession("other-application", SystemTenantId, AccessPermissions.TenantAccessGrants.Delegate),
        GetSession("tenant-administrator", TenantId, AccessPermissions.Administrator),
        GetSession("viewer", SystemTenantId, AccessPermissions.TenantAccessGrants.View),
        GetSession("manager", SystemTenantId, AccessPermissions.TenantAccessGrants.Manage, SupportId)
    }.ToDictionary(item => item.IdentityName);

    private WebApplication _app = null!;
    private FixtureTimeProvider _timeProvider = null!;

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
        _timeProvider = new(new(2026, 12, 7, 8, 0, 0, TimeSpan.Zero));

        var builder = WebApplication.CreateSlimBuilder();
        var databaseName = $"{Guid.NewGuid()}";

        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();

        var bus = new Mock<IBus>();

        bus.SetReturnsDefault(Task.FromResult<IEnumerable<Shuttle.Hopper.TransportMessage>>([]));

        builder.Services.AddApiVersioning(options => options.ApiVersionReader = new UrlSegmentApiVersionReader());
        builder.Services
            .AddSingleton<TimeProvider>(_timeProvider)
            .AddSingleton(bus.Object)
            .AddSingleton<FixtureEventStore>()
            .AddSingleton<IIdKeyRepository, FixtureIdKeyRepository>()
            .AddScoped<IEventStore, ProjectingEventStore>()
            .AddScoped<ITenantAccessGrantQuery, TenantAccessGrantQuery>()
            .AddScoped<ITenantAccessScopeQuery, TenantAccessScopeQuery>()
            .AddScoped<ITenantQuery, TenantQuery>()
            .AddScoped<IIdentityQuery, IdentityQuery>()
            .AddDbContext<AccessDbContext>(options => options.UseInMemoryDatabase(databaseName))
            .AddMediator()
            .AddParticipantsFrom(typeof(TenantAccessGrantParticipant).Assembly);
        builder.Services.AddOptions<AccessOptions>();
        builder.Services.AddAccessAuthorization().UseSessionResolver<FixtureSessionResolver>();

        _app = builder.Build();
        _app.UseAuthentication();
        _app.UseAccessAuthorization();
        _app.MapTenantAccessEndpoints(_app.NewApiVersionSet().HasApiVersion(new(1, 0)).Build());

        using (var scope = _app.Services.CreateScope())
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

        await _app.StartAsync();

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
        await _app.DisposeAsync();
    }

    private static void AddIdentity(AccessDbContext dbContext, Guid id, string name, params Guid[] tenantIds)
    {
        dbContext.Identities.Add(new() { Id = id, Name = name });
        dbContext.IdentityTenants.AddRange(tenantIds.Select(tenantId => new SqlServer.Models.IdentityTenant { IdentityId = id, TenantId = tenantId }));
    }

    private ITenantAccessApi GetClient(string? sessionName)
    {
        var httpClient = new HttpClient { BaseAddress = new(_app.Urls.First()) };

        if (sessionName != null)
        {
            httpClient.DefaultRequestHeaders.Authorization = new("Fixture", sessionName);
        }

        return new AccessClient(httpClient).TenantAccess;
    }

    private static T Get<T>(Guid identityId, Guid? tenantId = null, string scope = Employees, bool isWriteAllowed = false, int durationHours = 24) where T : Contracts.GrantTenantAccess, new()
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

    private async Task<Guid> RequestAsync()
    {
        var response = await GetClient("application").RequestAsync(Get<Contracts.RequestTenantAccess>(SupportId, isWriteAllowed: true));

        AssertStatus(response, HttpStatusCode.OK);

        return response.Content!.Id;
    }

    private async Task<Guid> RequestEmergencyAsync(string? legalBasis = null, string? legalBasisConfirmedBy = null)
    {
        var message = Get<Contracts.RequestEmergencyTenantAccess>(SupportId, durationHours: 4);

        message.Category = (int)EmergencyAccessCategory.Security;
        message.LegalBasis = legalBasis;
        message.LegalBasisConfirmedBy = legalBasisConfirmedBy;

        var response = await GetClient("application").RequestEmergencyAsync(message);

        AssertStatus(response, HttpStatusCode.OK);

        return response.Content!.Id;
    }

    private async Task<Contracts.TenantAccessGrant> GetGrantAsync(Guid id, bool shouldIncludeInternal = false)
    {
        var response = await GetClient("application").GetAsync(id, shouldIncludeInternal);

        AssertStatus(response, HttpStatusCode.OK);

        return response.Content!;
    }

    private static void AssertStatus(IApiResponse response, HttpStatusCode expected)
    {
        Assert.That(response.StatusCode, Is.EqualTo(expected), (response.Error as Refit.ApiException)?.Content ?? response.Error?.Message);
    }

    private static Contracts.TenantAccessGrantDecision By(Guid? identityId)
    {
        return new() { IdentityId = identityId };
    }

    [Test]
    public async Task Should_give_approve_and_revoke_access_async()
    {
        var client = GetClient("application");
        var id = await RequestAsync();

        Assert.That((await GetGrantAsync(id)).StatusName, Is.EqualTo(nameof(TenantAccessGrantStatus.Requested)));

        AssertStatus(await client.ApproveAsync(id, new() { IdentityId = AdministratorId, IsWriteAllowed = false }), HttpStatusCode.OK);

        var grant = await GetGrantAsync(id);

        Assert.That(grant.StatusName, Is.EqualTo(nameof(TenantAccessGrantStatus.Active)));
        Assert.That(grant.IsWriteAllowed, Is.False);
        Assert.That(grant.TenantName, Is.EqualTo("Tenant"));
        Assert.That(grant.RequestedBy, Is.EqualTo("support"));
        Assert.That(grant.GrantedBy, Is.EqualTo("administrator"));

        AssertStatus(await client.RevokeAsync(id, By(AdministratorId)), HttpStatusCode.OK);
        AssertStatus(await client.RevokeAsync(id, By(AdministratorId)), HttpStatusCode.OK);

        Assert.That((await GetGrantAsync(id)).StatusName, Is.EqualTo(nameof(TenantAccessGrantStatus.Revoked)));
        AssertStatus(await client.ApproveAsync(id, new() { IdentityId = AdministratorId }), HttpStatusCode.Conflict);

        var given = await client.GrantAsync(Get<Contracts.GrantTenantAccess>(AdministratorId));

        AssertStatus(given, HttpStatusCode.OK);
        Assert.That((await client.SearchAsync(new() { TenantId = TenantId })).Content!.Single().Id, Is.EqualTo(given.Content!.Id));
    }

    [Test]
    public async Task Should_not_let_the_system_tenant_or_another_tenant_decide_on_access_async()
    {
        var client = GetClient("application");
        var id = await RequestAsync();

        foreach (var identityId in new[] { SupportId, OtherSupportId, SupportAdministratorId, SupportByRoleId, OtherAdministratorId, Guid.NewGuid(), Guid.Empty })
        {
            AssertStatus(await client.GrantAsync(Get<Contracts.GrantTenantAccess>(identityId)), HttpStatusCode.Forbidden);
            AssertStatus(await client.ApproveAsync(id, new() { IdentityId = identityId }), HttpStatusCode.Forbidden);
            AssertStatus(await client.DeclineAsync(id, By(identityId)), HttpStatusCode.Forbidden);
        }

        AssertStatus(await client.DeclineAsync(id, By(null)), HttpStatusCode.Forbidden);

        Assert.That((await client.SearchAsync(new() { ShouldIncludeInactive = true, ShouldIncludeInternal = true })).Content!.Single().StatusName, Is.EqualTo(nameof(TenantAccessGrantStatus.Requested)));

        AssertStatus(await client.DeclineAsync(id, By(AdministratorId)), HttpStatusCode.OK);
    }

    [Test]
    public async Task Should_only_let_the_system_tenant_request_access_async()
    {
        var client = GetClient("application");

        AssertStatus(await client.RequestAsync(Get<Contracts.RequestTenantAccess>(AdministratorId)), HttpStatusCode.Forbidden);

        var emergency = Get<Contracts.RequestEmergencyTenantAccess>(AdministratorId, durationHours: 1);

        emergency.Category = 1;

        AssertStatus(await client.RequestEmergencyAsync(emergency), HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task Should_reject_invalid_requests_async()
    {
        var client = GetClient("application");

        AssertStatus(await client.RequestAsync(Get<Contracts.RequestTenantAccess>(SupportId, SystemTenantId)), HttpStatusCode.BadRequest);
        AssertStatus(await client.RequestAsync(Get<Contracts.RequestTenantAccess>(SupportId, InactiveTenantId)), HttpStatusCode.BadRequest);
        AssertStatus(await client.RequestAsync(Get<Contracts.RequestTenantAccess>(SupportId, Guid.NewGuid())), HttpStatusCode.BadRequest);
        AssertStatus(await client.RequestAsync(Get<Contracts.RequestTenantAccess>(SupportId, durationHours: 5)), HttpStatusCode.BadRequest);
        AssertStatus(await client.RequestAsync(Get<Contracts.RequestTenantAccess>(SupportId, scope: "employees")), HttpStatusCode.BadRequest);
        AssertStatus(await client.RequestAsync(Get<Contracts.RequestTenantAccess>(SupportId, scope: Audit, isWriteAllowed: true)), HttpStatusCode.BadRequest);
        AssertStatus(await client.RequestAsync(Get<Contracts.RequestTenantAccess>(SupportId, scope: "sample://unknown")), HttpStatusCode.Forbidden);
        AssertStatus(await client.SearchAsync(new() { TenantId = Guid.Empty }), HttpStatusCode.BadRequest);
        AssertStatus(await client.GetAsync(Guid.NewGuid()), HttpStatusCode.NotFound);
        AssertStatus(await client.RevokeAsync(Guid.NewGuid(), By(SupportId)), HttpStatusCode.NotFound);
    }

    [Test]
    public async Task Should_keep_applications_apart_async()
    {
        var other = GetClient("other-application");
        var id = await RequestAsync();

        AssertStatus(await other.RegisterScopesAsync(new() { Scopes = [new() { Name = "sample://more", Description = "More" }] }), HttpStatusCode.Forbidden);
        AssertStatus(await other.RegisterScopesAsync(new() { Scopes = [new() { Name = "other://area", Description = "Area" }] }), HttpStatusCode.OK);
        AssertStatus(await other.GrantAsync(Get<Contracts.GrantTenantAccess>(AdministratorId)), HttpStatusCode.Forbidden);
        AssertStatus(await other.ApproveAsync(id, new() { IdentityId = AdministratorId }), HttpStatusCode.NotFound);
        AssertStatus(await other.RevokeAsync(id, By(SupportId)), HttpStatusCode.NotFound);
        AssertStatus(await other.GetAsync(id), HttpStatusCode.NotFound);
        AssertStatus(await other.RecordReviewAlertAsync(id), HttpStatusCode.NotFound);

        Assert.That((await other.SearchAsync(new() { ShouldIncludeInactive = true })).Content, Is.Empty);
    }

    [Test]
    public async Task Should_require_a_permission_in_the_system_tenant_async()
    {
        var id = await RequestAsync();

        foreach (var (sessionName, expected) in new[] { ((string?)null, HttpStatusCode.Unauthorized), ("tenant-administrator", HttpStatusCode.Forbidden), ("viewer", HttpStatusCode.Forbidden), ("manager", HttpStatusCode.Forbidden) })
        {
            var client = GetClient(sessionName);

            AssertStatus(await client.GrantAsync(Get<Contracts.GrantTenantAccess>(AdministratorId)), expected);
            AssertStatus(await client.RequestAsync(Get<Contracts.RequestTenantAccess>(SupportId)), expected);
            AssertStatus(await client.RequestEmergencyAsync(Get<Contracts.RequestEmergencyTenantAccess>(SupportId)), expected);
            AssertStatus(await client.ApproveAsync(id, new() { IdentityId = AdministratorId }), expected);
            AssertStatus(await client.DeclineAsync(id, By(AdministratorId)), expected);
            AssertStatus(await client.ActivateAsync(id, By(SupportId)), expected);
            AssertStatus(await client.ReviewAsync(id, new() { IdentityId = SupportId }), expected);
            AssertStatus(await client.ReleaseNotificationAsync(id, By(SupportId)), expected);
            AssertStatus(await client.RecordReviewAlertAsync(id), expected);
            AssertStatus(await client.RegisterScopesAsync(new() { Scopes = [new() { Name = "new://area", Description = "Area" }] }), expected);
            AssertStatus(await client.RevokeAsync(id, By(SupportId)), expected);

            var canView = sessionName == "viewer";

            AssertStatus(await client.SearchAsync(new()), canView ? HttpStatusCode.OK : expected);
            AssertStatus(await client.GetAsync(id), canView ? HttpStatusCode.OK : expected);
        }

        Assert.That((await GetGrantAsync(id)).StatusName, Is.EqualTo(nameof(TenantAccessGrantStatus.Requested)));
    }

    [Test]
    public async Task Should_only_revoke_directly_with_the_permission_to_manage_async()
    {
        var id = (await GetClient("application").GrantAsync(Get<Contracts.GrantTenantAccess>(AdministratorId))).Content!.Id;

        AssertStatus(await GetClient("application").RevokeAsync(id, By(null)), HttpStatusCode.Forbidden);
        AssertStatus(await GetClient("application").RevokeAsync(id, By(OtherAdministratorId)), HttpStatusCode.NotFound);
        AssertStatus(await GetClient("viewer").RevokeAsync(id, By(null)), HttpStatusCode.Forbidden);
        AssertStatus(await GetClient("manager").RevokeAsync(id, By(null)), HttpStatusCode.OK);

        Assert.That((await GetGrantAsync(id)).RevokedBy, Is.EqualTo("support"));
    }

    [Test]
    public async Task Should_approve_and_review_an_emergency_async()
    {
        var client = GetClient("application");
        var id = await RequestEmergencyAsync("a law", "a lawyer");

        AssertStatus(await client.GetAsync(id), HttpStatusCode.NotFound);
        AssertStatus(await client.ApproveAsync(id, new() { IdentityId = AdministratorId }), HttpStatusCode.Forbidden);
        AssertStatus(await client.ApproveAsync(id, new() { IdentityId = SupportId }), HttpStatusCode.Conflict);
        AssertStatus(await client.ApproveAsync(id, new() { IdentityId = OtherSupportId }), HttpStatusCode.OK);
        AssertStatus(await client.RevokeAsync(id, By(AdministratorId)), HttpStatusCode.NotFound);

        Assert.That((await client.SearchAsync(new() { TenantId = TenantId, ShouldIncludeInactive = true })).Content, Is.Empty);

        _timeProvider.Advance(TimeSpan.FromHours(4));

        AssertStatus(await client.RecordReviewAlertAsync(id), HttpStatusCode.Conflict);
        AssertStatus(await client.ReviewAsync(id, new() { IdentityId = OtherSupportId, Outcome = 1, Notes = "notes" }), HttpStatusCode.Conflict);
        AssertStatus(await client.ReviewAsync(id, new() { IdentityId = ReviewerId, Outcome = 3, Notes = "notes" }), HttpStatusCode.BadRequest);

        _timeProvider.Advance(TimeSpan.FromDays(7));

        AssertStatus(await client.RecordReviewAlertAsync(id), HttpStatusCode.OK);
        AssertStatus(await client.ReviewAsync(id, new() { IdentityId = ReviewerId, Outcome = 1, Notes = "notes" }), HttpStatusCode.OK);

        var grant = await GetGrantAsync(id, true);

        Assert.That(grant.Internal!.ReviewedBy, Is.EqualTo("reviewer"));
        Assert.That(grant.Internal.ReviewOutcomeName, Is.EqualTo("Justified"));
        Assert.That(grant.Internal.ReviewAlertedAt, Is.Not.Null);
        Assert.That(grant.Internal.IsNotificationWithheld, Is.True);

        AssertStatus(await client.ReleaseNotificationAsync(id, By(SupportId)), HttpStatusCode.OK);

        Assert.That((await GetGrantAsync(id)).Internal, Is.Null);
    }

    [Test]
    public async Task Should_start_an_emergency_without_approval_async()
    {
        var client = GetClient("application");
        var id = await RequestEmergencyAsync();

        AssertStatus(await client.ActivateAsync(id, By(OtherSupportId)), HttpStatusCode.Conflict);
        AssertStatus(await client.ActivateAsync(id, By(SupportId)), HttpStatusCode.OK);

        var grant = await GetGrantAsync(id);

        Assert.That(grant.IsUnapproved, Is.True);
        Assert.That(grant.ExpiresAt, Is.EqualTo(_timeProvider.Now.AddHours(1)));
    }

    [Test]
    public async Task Should_be_able_to_register_the_scopes_each_time_the_application_starts_async()
    {
        var client = GetClient("application");

        AssertStatus(await client.RegisterScopesAsync(new() { Scopes = [new() { Name = Employees, Description = "Employees", IsWriteAvailable = true }] }), HttpStatusCode.OK);
        AssertStatus(await client.RegisterScopesAsync(new() { Scopes = [new() { Name = Employees, Description = "Changed" }] }), HttpStatusCode.OK);
        AssertStatus(await client.RegisterScopesAsync(new() { Scopes = [new() { Name = Employees, Description = "Changed" }, new() { Name = "other://area", Description = "Area" }] }), HttpStatusCode.BadRequest);
        AssertStatus(await client.RegisterScopesAsync(new()), HttpStatusCode.BadRequest);

        using var scope = _app.Services.CreateScope();

        var scopes = (await scope.ServiceProvider.GetRequiredService<ITenantAccessScopeQuery>().SearchAsync(new())).ToList();

        Assert.That(scopes.Select(item => item.Name), Is.EqualTo(new[] { Audit, Employees }));
        Assert.That(scopes.Last().Description, Is.EqualTo("Changed"));
        Assert.That(scopes.Last().IsWriteAvailable, Is.False);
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
