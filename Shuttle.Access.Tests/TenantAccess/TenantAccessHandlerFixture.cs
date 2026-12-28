using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;
using NUnit.Framework;
using Shuttle.Access.EventProcessing.v1.EventHandlers;
using Shuttle.Access.Events.TenantAccessApplication.v1;
using Shuttle.Access.Events.TenantAccessGrant.v1;
using Shuttle.Access.Messages.v1;
using Shuttle.Access.SqlServer;
using Shuttle.Hopper;

namespace Shuttle.Access.Tests.TenantAccess;

[TestFixture]
public class TenantAccessHandlerFixture
{
    private const string Employees = "sample://employees";
    private const string Reviews = "sample://reviews";

    private static readonly DateTimeOffset Now = new(2026, 12, 7, 8, 0, 0, TimeSpan.Zero);
    private static readonly TenantAccessActor Administrator = new(Guid.NewGuid(), "administrator");
    private static readonly TenantAccessActor Support = new(Guid.NewGuid(), "support");
    private static readonly TenantAccessActor OtherSupport = new(Guid.NewGuid(), "other-support");
    private static readonly TenantAccessOptions Options = new();

    private Mock<IBus> _bus = null!;
    private AccessDbContext _dbContext = null!;
    private TenantAccessHandler _handler = null!;
    private Guid _tenantId;

    [SetUp]
    public void SetUp()
    {
        _tenantId = Guid.NewGuid();
        _dbContext = new(new DbContextOptionsBuilder<AccessDbContext>().UseInMemoryDatabase($"{Guid.NewGuid()}").Options);
        _dbContext.Tenants.Add(new() { Id = _tenantId, Name = "Tenant", Status = 1 });
        _dbContext.SaveChanges();

        _bus = new();
        _bus.SetReturnsDefault(Task.FromResult<IEnumerable<Shuttle.Hopper.TransportMessage>>([]));

        _handler = new(_dbContext, _bus.Object);
    }

    [TearDown]
    public void TearDown()
    {
        _dbContext.Dispose();
    }

    private IReadOnlyList<TenantAccessGrantMessage> GetPublished()
    {
        return _bus.Invocations.SelectMany(item => item.Arguments).OfType<TenantAccessGrantMessage>().ToList();
    }

    private async Task<Guid> ProjectAsync(params object?[] events)
    {
        var id = Guid.NewGuid();

        foreach (var @event in events)
        {
            await ProjectingEventStore.ProjectAsync(_handler, id, @event!);
        }

        return id;
    }

    private async Task<List<Query.TenantAccessGrant>> SearchAsync(Query.TenantAccessGrant.Specification specification, DateTimeOffset now)
    {
        var query = new TenantAccessGrantQuery(_dbContext, new FixtureTimeProvider(now));
        var result = (await query.SearchAsync(specification)).ToList();

        if (specification.MaximumRows == 0)
        {
            Assert.That(await query.CountAsync(specification), Is.EqualTo(result.Count));
        }

        return result;
    }

    [Test]
    public async Task Should_project_the_events_async()
    {
        var grant = new TenantAccessGrant();

        var id = await ProjectAsync(
            grant.Request(_tenantId, "TEST-1", "reason", [Employees, Reviews], true, 72, Options, Now, Support),
            grant.Approve([Employees], false, 24, Options, Now.AddHours(1), Administrator),
            grant.Revoke(Now.AddHours(2), Administrator));

        var item = (await SearchAsync(new Query.TenantAccessGrant.Specification().AddId(id).IncludeInactive(), Now.AddHours(3))).Single();

        Assert.That(item.TenantName, Is.EqualTo("Tenant"));
        Assert.That(item.Application, Is.EqualTo("sample"));
        Assert.That(item.Scopes, Is.EqualTo(new[] { Employees }));
        Assert.That(item.IsWriteAllowed, Is.False);
        Assert.That(item.DurationHours, Is.EqualTo(24));
        Assert.That(item.RequestedBy, Is.EqualTo("support"));
        Assert.That(item.GrantedBy, Is.EqualTo("administrator"));
        Assert.That(item.RevokedBy, Is.EqualTo("administrator"));
        Assert.That(item.Status, Is.EqualTo(TenantAccessGrantStatus.Revoked));
        Assert.That(item.Internal, Is.Null);

        Assert.That(GetPublished().Select(message => message.GetType()), Is.EqualTo(new[] { typeof(TenantAccessRequested), typeof(TenantAccessGranted), typeof(TenantAccessRevoked) }));
        Assert.That(GetPublished().All(message => message.Id == id && message.TenantId == _tenantId && message is { Application: "sample", IsVisibleToTenant: true }), Is.True);
    }

    [Test]
    public async Task Should_not_widen_or_reopen_a_grant_when_an_earlier_event_is_projected_later_async()
    {
        var grant = new TenantAccessGrant();
        var requested = grant.Request(_tenantId, "TEST-1", "reason", [Employees, Reviews], true, 72, Options, Now, Support);
        var granted = grant.Approve([Employees], false, 24, Options, Now, Administrator);
        var revoked = grant.Revoke(Now.AddHours(1), Administrator);

        var id = await ProjectAsync(granted, revoked, requested, granted);
        var item = (await SearchAsync(new Query.TenantAccessGrant.Specification().AddId(id).IncludeInactive(), Now.AddHours(2))).Single();

        Assert.That(item.Status, Is.EqualTo(TenantAccessGrantStatus.Revoked));
        Assert.That(item.Scopes, Is.EqualTo(new[] { Employees }));
        Assert.That(item.IsWriteAllowed, Is.False);
        Assert.That(item.DurationHours, Is.EqualTo(24));
        Assert.That(item.RequestedAt, Is.EqualTo(Now));
    }

    [Test]
    public async Task Should_only_return_the_open_grants_unless_inactive_ones_are_included_async()
    {
        var active = await ProjectAsync(new TenantAccessGrant().Grant(_tenantId, "ACTIVE", "reason", [Employees], false, 72, Options, Now, Administrator));
        var requested = await ProjectAsync(new TenantAccessGrant().Request(_tenantId, "REQUESTED", "reason", [Employees], false, 24, Options, Now, Support));

        await ProjectAsync(new TenantAccessGrant().Grant(_tenantId, "EXPIRED", "reason", [Employees], false, 4, Options, Now, Administrator));
        await ProjectAsync(new TenantAccessGrant().Request(_tenantId, "LAPSED", "reason", [Employees], false, 24, Options, Now.AddDays(-7), Support));
        await ProjectAsync(new TenantAccessGrant().Grant(Guid.NewGuid(), "OTHER", "reason", ["other://employees"], false, 72, Options, Now, Administrator));

        var now = Now.AddHours(4);

        Assert.That((await SearchAsync(new Query.TenantAccessGrant.Specification().WithTenantId(_tenantId), now)).Select(item => item.Id), Is.EquivalentTo(new[] { active, requested }));
        Assert.That(await SearchAsync(new Query.TenantAccessGrant.Specification().WithTenantId(_tenantId).IncludeInactive(), now), Has.Count.EqualTo(4));
        Assert.That(await SearchAsync(new Query.TenantAccessGrant.Specification().WithApplication("other"), now), Has.Count.EqualTo(1));
        Assert.That(await SearchAsync(new Query.TenantAccessGrant.Specification().IncludeInactive().WithMaximumRows(2), now), Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Should_only_return_the_grants_of_the_application_async()
    {
        var identityId = Guid.NewGuid();

        await ProjectAsync(
            new ScopeRegistered { Application = "sample", IdentityId = identityId, Name = Employees, Description = "Employees" },
            new ScopeRegistered { Application = "other", IdentityId = Guid.NewGuid(), Name = "other://employees", Description = "Employees" });

        var id = await ProjectAsync(new TenantAccessGrant().Grant(_tenantId, "TEST-1", "reason", [Employees], false, 72, Options, Now, Administrator));

        await ProjectAsync(new TenantAccessGrant().Grant(_tenantId, "TEST-2", "reason", ["other://employees"], false, 72, Options, Now, Administrator));

        Assert.That((await SearchAsync(new Query.TenantAccessGrant.Specification().WithApplicationIdentityId(identityId), Now)).Single().Id, Is.EqualTo(id));
        Assert.That(await SearchAsync(new Query.TenantAccessGrant.Specification().WithApplicationIdentityId(Guid.NewGuid()), Now), Is.Empty);
    }

    [Test]
    public void Should_be_able_to_translate_the_queries_to_sql()
    {
        // the in-memory database also accepts what SQL Server cannot; the connection is only opened after the translation
        using var dbContext = new AccessDbContext(new DbContextOptionsBuilder<AccessDbContext>()
            .UseSqlServer("Data Source=.;Initial Catalog=Access;Integrated Security=True;TrustServerCertificate=True")
            .AddInterceptors(new OpeningInterceptor())
            .Options);

        var grants = new Query.TenantAccessGrant.Specification().AddId(Guid.NewGuid()).ExcludeId(Guid.NewGuid()).WithTenantId(_tenantId).WithApplication("sample").WithApplicationIdentityId(Guid.NewGuid()).WithMaximumRows(1);
        var log = new Query.TenantAccessLog.Specification().AddId(Guid.NewGuid()).ExcludeId(Guid.NewGuid()).WithTenantId(_tenantId).WithApplication("sample").WithApplicationIdentityId(Guid.NewGuid()).WithTenantAccessGrantId(Guid.NewGuid()).WithIdentityId(Guid.NewGuid()).WithOutcome(TenantAccessOutcome.Denied).WithAccessedAtFromInclusive(Now).WithAccessedAtToExclusive(Now.AddDays(1)).WithPage(2, 10);
        var scopes = new Query.TenantAccessScope.Specification().AddNames([Employees]).WithApplication("sample").WithIdentityId(Guid.NewGuid());

        Assert.That(async () => await new TenantAccessGrantQuery(dbContext).SearchAsync(grants), Throws.TypeOf<OpeningException>());
        Assert.That(async () => await new TenantAccessGrantQuery(dbContext).CountAsync(grants.WithOutstanding()), Throws.TypeOf<OpeningException>());
        Assert.That(async () => await new TenantAccessScopeQuery(dbContext).SearchAsync(scopes), Throws.TypeOf<OpeningException>());
        Assert.That(async () => await new TenantAccessLogQuery(dbContext).SearchAsync(log), Throws.TypeOf<OpeningException>());
        Assert.That(async () => await new TenantAccessLogQuery(dbContext).CountAsync(log), Throws.TypeOf<OpeningException>());
    }

    private class OpeningException : Exception;

    private class OpeningInterceptor : DbConnectionInterceptor
    {
        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            throw new OpeningException();
        }
    }

    [Test]
    public async Task Should_hide_an_emergency_that_the_tenant_may_not_know_about_async()
    {
        var grant = new TenantAccessGrant();

        var id = await ProjectAsync(
            grant.RequestEmergency(_tenantId, EmergencyAccessCategory.Legal, "TEST-1", "reason", [Employees], false, 4, "a law", "a lawyer", Options, Now, Support),
            grant.Approve([Employees], false, 4, Options, Now, OtherSupport));

        var tenant = new Query.TenantAccessGrant.Specification().WithTenantId(_tenantId).IncludeInactive();
        var support = new Query.TenantAccessGrant.Specification().WithTenantId(_tenantId).WithOutstanding().IncludeInternal();

        Assert.That(await SearchAsync(tenant, Now), Is.Empty);
        Assert.That(await SearchAsync(support, Now), Is.Empty, "The access has not ended yet.");
        Assert.That(GetPublished().Any(item => item.IsVisibleToTenant), Is.False);

        var endedAt = Now.AddHours(4);
        var item = (await SearchAsync(support, endedAt)).Single();

        Assert.That(item.Category, Is.EqualTo(EmergencyAccessCategory.Legal));
        Assert.That(item.Internal!.IsNotificationWithheld, Is.True);
        Assert.That(item.Internal.LegalBasis, Is.EqualTo("a law"));
        Assert.That(item.Internal.ReviewDueAt, Is.EqualTo(grant.ReviewDueAt));

        await ProjectingEventStore.ProjectAsync(_handler, id, grant.Review(EmergencyAccessReviewOutcome.Justified, "notes", endedAt, new(Guid.NewGuid(), "reviewer")));

        Assert.That((await SearchAsync(support, endedAt)).Single().Internal!.ReviewOutcome, Is.EqualTo(EmergencyAccessReviewOutcome.Justified), "The tenant still has to be notified.");

        await ProjectingEventStore.ProjectAsync(_handler, id, grant.ReleaseNotification(endedAt, Support));

        Assert.That(await SearchAsync(support, endedAt), Is.Empty);

        var visible = (await SearchAsync(tenant, endedAt)).Single();

        Assert.That(visible.Internal, Is.Null, "The tenant does not see the legal basis or the review.");
        Assert.That(GetPublished().Last(), Is.TypeOf<TenantAccessNotificationReleased>());
        Assert.That(GetPublished().Last().IsVisibleToTenant, Is.True);
    }
}
