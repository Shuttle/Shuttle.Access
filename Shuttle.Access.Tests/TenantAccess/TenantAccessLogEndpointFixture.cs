using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Shuttle.Access.SqlServer;
using Contracts = Shuttle.Access.WebApi.Contracts.v1;

namespace Shuttle.Access.Tests.TenantAccess;

[TestFixture]
public class TenantAccessLogEndpointFixture : TenantAccessEndpointFixtureBase
{
    private static Contracts.AuthorizeTenantAccess GetMessage(TenantAccessType access = TenantAccessType.Read, string? scope = Employees, Guid? identityId = null, Guid? tenantId = null)
    {
        return new()
        {
            IdentityId = identityId ?? SupportId,
            TenantId = tenantId ?? TenantId,
            Application = "sample",
            Scope = scope,
            Access = (int)access,
            Operation = "POST /employees/search",
            FilterNames = ["Name", "RegisteredAtFromInclusive"]
        };
    }

    private async Task<Contracts.TenantAccessDecision> AuthorizeAsync(Contracts.AuthorizeTenantAccess message, TenantAccessOutcome expected)
    {
        var response = await GetClient("application").AuthorizeAsync(message);

        AssertStatus(response, HttpStatusCode.OK);

        var decision = response.Content!;

        Assert.That(decision.OutcomeName, Is.EqualTo(expected.ToString()));
        Assert.That(decision.Outcome, Is.EqualTo((int)expected));
        Assert.That(decision.IsAllowed, Is.EqualTo(expected != TenantAccessOutcome.Denied));

        return decision;
    }

    private async Task<Guid> GrantAsync(string scope = Employees, bool isWriteAllowed = false, int durationHours = 24)
    {
        var response = await GetClient("application").GrantAsync(Get<Contracts.GrantTenantAccess>(AdministratorId, scope: scope, isWriteAllowed: isWriteAllowed, durationHours: durationHours));

        AssertStatus(response, HttpStatusCode.OK);

        return response.Content!.Id;
    }

    private async Task<List<Contracts.TenantAccessLog>> SearchAsync(Contracts.TenantAccessLog.Specification? specification = null, string sessionName = "application")
    {
        var response = await GetClient(sessionName).SearchLogAsync(specification ?? new());

        AssertStatus(response, HttpStatusCode.OK);

        return response.Content!;
    }

    private async Task ChangeModelAsync(Guid id, Action<SqlServer.Models.TenantAccessGrant> change)
    {
        using var scope = App.Services.CreateScope();

        var dbContext = scope.ServiceProvider.GetRequiredService<AccessDbContext>();

        change(await dbContext.TenantAccessGrants.SingleAsync(item => item.Id == id));

        await dbContext.SaveChangesAsync();
    }

    [Test]
    public async Task Should_only_allow_what_has_been_granted_async()
    {
        await AuthorizeAsync(GetMessage(), TenantAccessOutcome.Denied);

        var id = await GrantAsync();

        Assert.That((await AuthorizeAsync(GetMessage(), TenantAccessOutcome.Allowed)).TenantAccessGrantId, Is.EqualTo(id));

        await AuthorizeAsync(GetMessage(TenantAccessType.Write), TenantAccessOutcome.Denied);
        await AuthorizeAsync(GetMessage(scope: Audit), TenantAccessOutcome.Denied);
        await AuthorizeAsync(GetMessage(tenantId: OtherTenantId), TenantAccessOutcome.Denied);
        await AuthorizeAsync(GetMessage(scope: null), TenantAccessOutcome.Denied);

        await GrantAsync(isWriteAllowed: true);
        await AuthorizeAsync(GetMessage(TenantAccessType.Write), TenantAccessOutcome.Allowed);
        await AuthorizeAsync(GetMessage(TenantAccessType.Prohibited), TenantAccessOutcome.Denied);
    }

    [Test]
    public async Task Should_not_allow_access_once_the_grant_has_ended_async()
    {
        var id = await GrantAsync();

        await AuthorizeAsync(GetMessage(), TenantAccessOutcome.Allowed);
        AssertStatus(await GetClient("application").RevokeAsync(id, By(AdministratorId)), HttpStatusCode.OK);
        await AuthorizeAsync(GetMessage(), TenantAccessOutcome.Denied);

        await GrantAsync(durationHours: 4);
        Clock.Advance(TimeSpan.FromHours(4).Subtract(TimeSpan.FromTicks(1)));
        await AuthorizeAsync(GetMessage(), TenantAccessOutcome.Allowed);
        Clock.Advance(TimeSpan.FromTicks(1));
        await AuthorizeAsync(GetMessage(), TenantAccessOutcome.Denied);
    }

    [Test]
    public async Task Should_not_allow_access_with_a_request_async()
    {
        await RequestAsync();
        await RequestEmergencyAsync();

        await AuthorizeAsync(GetMessage(), TenantAccessOutcome.Denied);
    }

    [Test]
    public async Task Should_not_rely_on_a_projection_that_is_behind_async()
    {
        var id = await GrantAsync();

        AssertStatus(await GetClient("application").RevokeAsync(id, By(AdministratorId)), HttpStatusCode.OK);
        await ChangeModelAsync(id, model => model.RevokedAt = null);

        Assert.That((await GetGrantAsync(id)).StatusName, Is.EqualTo(nameof(TenantAccessGrantStatus.Active)));
        await AuthorizeAsync(GetMessage(), TenantAccessOutcome.Denied);

        await ChangeModelAsync(await GrantAsync(), model =>
        {
            model.IsWriteAllowed = true;
            model.Scopes = [Employees, Audit];
        });

        await AuthorizeAsync(GetMessage(), TenantAccessOutcome.Allowed);
        await AuthorizeAsync(GetMessage(TenantAccessType.Write), TenantAccessOutcome.Denied);
        await AuthorizeAsync(GetMessage(scope: Audit), TenantAccessOutcome.Denied);
    }

    [Test]
    public async Task Should_not_allow_writing_to_a_scope_that_can_only_be_read_async()
    {
        var response = await GetClient("application").GrantAsync(new()
        {
            IdentityId = AdministratorId,
            TenantId = TenantId,
            TicketReference = "TEST-1",
            Reason = "reason",
            Scopes = [Employees, Audit],
            IsWriteAllowed = true,
            DurationHours = 24
        });

        AssertStatus(response, HttpStatusCode.OK);

        await AuthorizeAsync(GetMessage(TenantAccessType.Write), TenantAccessOutcome.Allowed);
        await AuthorizeAsync(GetMessage(scope: Audit), TenantAccessOutcome.Allowed);
        await AuthorizeAsync(GetMessage(TenantAccessType.Write, Audit), TenantAccessOutcome.Denied);
    }

    [Test]
    public async Task Should_prefer_what_the_tenant_has_given_to_an_emergency_async()
    {
        var emergency = await RequestEmergencyAsync();

        AssertStatus(await GetClient("application").ApproveAsync(emergency, new() { IdentityId = OtherSupportId }), HttpStatusCode.OK);
        Assert.That((await AuthorizeAsync(GetMessage(), TenantAccessOutcome.Allowed)).TenantAccessGrantId, Is.EqualTo(emergency));

        // it ends at the same time
        var id = await GrantAsync(durationHours: 4);

        Assert.That((await AuthorizeAsync(GetMessage(), TenantAccessOutcome.Allowed)).TenantAccessGrantId, Is.EqualTo(id));
    }

    [Test]
    public async Task Should_log_what_would_have_been_denied_when_the_application_does_not_enforce_it_async()
    {
        var message = GetMessage();

        message.IsLogOnly = true;

        await AuthorizeAsync(message, TenantAccessOutcome.AllowedWithoutGrant);
        await GrantAsync();
        await AuthorizeAsync(message, TenantAccessOutcome.Allowed);

        Assert.That(await SearchAsync(new() { Outcome = (int)TenantAccessOutcome.AllowedWithoutGrant }), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Should_only_log_the_access_when_no_grant_is_required_async()
    {
        var message = GetMessage(scope: null);

        message.IsGrantRequired = false;

        await AuthorizeAsync(message, TenantAccessOutcome.Allowed);

        message.Access = (int)TenantAccessType.Prohibited;

        await AuthorizeAsync(message, TenantAccessOutcome.Denied);
        Assert.That(await SearchAsync(), Has.Count.EqualTo(2));
    }

    [Test]
    public async Task Should_never_allow_someone_outside_the_system_tenant_async()
    {
        await GrantAsync();

        foreach (var identityId in new[] { AdministratorId, OtherAdministratorId })
        {
            var message = GetMessage(identityId: identityId);

            message.IsLogOnly = true;
            message.IsGrantRequired = false;

            Assert.That((await AuthorizeAsync(message, TenantAccessOutcome.Denied)).TenantAccessGrantId, Is.Null);
        }

        await AuthorizeAsync(GetMessage(identityId: SupportByRoleId), TenantAccessOutcome.Allowed);
        AssertStatus(await GetClient("application").AuthorizeAsync(GetMessage(identityId: Guid.NewGuid())), HttpStatusCode.Forbidden);
        AssertStatus(await GetClient("application").AuthorizeAsync(GetMessage(identityId: Guid.Empty)), HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task Should_reject_invalid_messages_and_not_log_them_async()
    {
        await GrantAsync();

        foreach (var (change, expected) in new (Action<Contracts.AuthorizeTenantAccess>, HttpStatusCode)[]
                 {
                     (message => message.TenantId = Guid.Empty, HttpStatusCode.BadRequest),
                     (message => message.TenantId = SystemTenantId, HttpStatusCode.BadRequest),
                     (message => message.Access = 0, HttpStatusCode.BadRequest),
                     (message => message.Operation = " ", HttpStatusCode.BadRequest),
                     (message => message.FilterNames = ["someone@example.com"], HttpStatusCode.BadRequest),
                     (message => message.FilterNames = ["John Smith"], HttpStatusCode.BadRequest),
                     (message => message.Application = string.Empty, HttpStatusCode.Forbidden),
                     (message => message.Application = "other", HttpStatusCode.Forbidden),
                     (message => message.Scope = "sample://unknown", HttpStatusCode.Forbidden)
                 })
        {
            var message = GetMessage();

            change(message);
            message.IsLogOnly = true;

            AssertStatus(await GetClient("application").AuthorizeAsync(message), expected);
        }

        AssertStatus(await GetClient("other-application").AuthorizeAsync(GetMessage()), HttpStatusCode.Forbidden);
        Assert.That(await SearchAsync(), Is.Empty);
    }

    [Test]
    public async Task Should_not_decide_when_the_log_cannot_be_written_async()
    {
        await GrantAsync();

        IsLogFailing = true;

        var response = await GetClient("application").AuthorizeAsync(GetMessage());

        AssertStatus(response, HttpStatusCode.InternalServerError);
        Assert.That(response.Content, Is.Null);
    }

    [Test]
    public async Task Should_log_who_accessed_what_and_when_async()
    {
        var id = await GrantAsync();
        var decision = await AuthorizeAsync(GetMessage(), TenantAccessOutcome.Allowed);
        var recordIds = new List<Guid> { Guid.NewGuid(), Guid.NewGuid() };
        var client = GetClient("application");

        Assert.That((await SearchAsync()).Single().RecordCount, Is.Null);

        AssertStatus(await client.AddRecordsAsync(decision.LogId, new() { RecordIds = [..recordIds, recordIds[0]] }), HttpStatusCode.OK);
        AssertStatus(await client.AddRecordsAsync(decision.LogId, new() { RecordIds = recordIds }), HttpStatusCode.OK);
        AssertStatus(await client.AddRecordsAsync(decision.LogId, new() { RecordIds = [] }), HttpStatusCode.Conflict);
        AssertStatus(await client.AddRecordsAsync(Guid.NewGuid(), new() { RecordIds = recordIds }), HttpStatusCode.NotFound);
        AssertStatus(await GetClient("other-application").AddRecordsAsync(decision.LogId, new() { RecordIds = recordIds }), HttpStatusCode.NotFound);

        var entry = (await SearchAsync()).Single();

        Assert.That(entry.Id, Is.EqualTo(decision.LogId));
        Assert.That(entry.AccessedAt, Is.EqualTo(Clock.Now));
        Assert.That(entry.TenantId, Is.EqualTo(TenantId));
        Assert.That(entry.TenantName, Is.EqualTo("Tenant"));
        Assert.That(entry.Application, Is.EqualTo("sample"));
        Assert.That(entry.TenantAccessGrantId, Is.EqualTo(id));
        Assert.That(entry.TicketReference, Is.EqualTo("TEST-1"));
        Assert.That(entry.IdentityId, Is.EqualTo(SupportId));
        Assert.That(entry.IdentityName, Is.EqualTo("support"));
        Assert.That(entry.Operation, Is.EqualTo("POST /employees/search"));
        Assert.That(entry.Scope, Is.EqualTo(Employees));
        Assert.That(entry.IsWrite, Is.False);
        Assert.That(entry.FilterNames, Is.EqualTo(new[] { "Name", "RegisteredAtFromInclusive" }));
        Assert.That(entry.RecordIds, Is.EquivalentTo(recordIds));
        Assert.That(entry.RecordCount, Is.EqualTo(2));

        var denied = await AuthorizeAsync(GetMessage(TenantAccessType.Write), TenantAccessOutcome.Denied);

        AssertStatus(await client.AddRecordsAsync(denied.LogId, new() { RecordIds = recordIds }), HttpStatusCode.Conflict);
    }

    [Test]
    public async Task Should_search_the_log_async()
    {
        var startedAt = Clock.Now;
        var id = await GrantAsync();

        await AuthorizeAsync(GetMessage(), TenantAccessOutcome.Allowed);
        Clock.Advance(TimeSpan.FromHours(1));
        await AuthorizeAsync(GetMessage(tenantId: OtherTenantId, identityId: OtherSupportId), TenantAccessOutcome.Denied);

        Assert.That((await SearchAsync()).Select(item => item.TenantId), Is.EqualTo(new[] { OtherTenantId, TenantId }), "The most recent comes first.");
        Assert.That((await SearchAsync(new() { TenantId = TenantId })).Single().TenantId, Is.EqualTo(TenantId));
        Assert.That((await SearchAsync(new() { TenantAccessGrantId = id })).Single().TenantId, Is.EqualTo(TenantId));
        Assert.That((await SearchAsync(new() { IdentityId = OtherSupportId })).Single().TenantId, Is.EqualTo(OtherTenantId));
        Assert.That((await SearchAsync(new() { Outcome = (int)TenantAccessOutcome.Denied })).Single().TenantId, Is.EqualTo(OtherTenantId));
        Assert.That((await SearchAsync(new() { AccessedAtFromInclusive = Clock.Now })).Single().TenantId, Is.EqualTo(OtherTenantId));
        Assert.That((await SearchAsync(new() { AccessedAtFromInclusive = startedAt, AccessedAtToExclusive = Clock.Now })).Single().TenantId, Is.EqualTo(TenantId));
        Assert.That((await SearchAsync(new() { PageSize = 1, PageNumber = 2 })).Single().TenantId, Is.EqualTo(TenantId));
        Assert.That(await SearchAsync(new() { Application = "other" }), Is.Empty);
        Assert.That(await SearchAsync(sessionName: "other-application"), Is.Empty);
        Assert.That(await SearchAsync(sessionName: "viewer"), Has.Count.EqualTo(2));

        var client = GetClient("application");

        AssertStatus(await client.SearchLogAsync(new() { TenantId = Guid.Empty }), HttpStatusCode.BadRequest);
        AssertStatus(await client.SearchLogAsync(new() { Outcome = 9 }), HttpStatusCode.BadRequest);
        AssertStatus(await client.SearchLogAsync(new() { AccessedAtFromInclusive = startedAt, AccessedAtToExclusive = startedAt }), HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task Should_hide_the_access_that_the_tenant_may_not_be_told_about_async()
    {
        var client = GetClient("application");
        var id = await RequestEmergencyAsync("a law", "a lawyer");

        AssertStatus(await client.ApproveAsync(id, new() { IdentityId = OtherSupportId }), HttpStatusCode.OK);

        var decision = await AuthorizeAsync(GetMessage(), TenantAccessOutcome.Allowed);

        AssertStatus(await client.AddRecordsAsync(decision.LogId, new() { RecordIds = [Guid.NewGuid()] }), HttpStatusCode.OK);

        Assert.That(await SearchAsync(new() { TenantId = TenantId }), Is.Empty);
        Assert.That(await SearchAsync(new() { TenantId = TenantId, ShouldIncludeInternal = true }), Has.Count.EqualTo(1));

        AssertStatus(await client.ReleaseNotificationAsync(id, By(SupportId)), HttpStatusCode.OK);

        Assert.That(await SearchAsync(new() { TenantId = TenantId }), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task Should_not_let_anyone_who_has_used_an_emergency_review_it_async()
    {
        var client = GetClient("application");
        var id = await RequestEmergencyAsync("a law", "a lawyer");

        AssertStatus(await client.ApproveAsync(id, new() { IdentityId = OtherSupportId }), HttpStatusCode.OK);
        await AuthorizeAsync(GetMessage(identityId: ReviewerId), TenantAccessOutcome.Allowed);
        Clock.Advance(TimeSpan.FromHours(4));

        AssertStatus(await client.ReviewAsync(id, new() { IdentityId = ReviewerId, Outcome = 1, Notes = "notes" }), HttpStatusCode.Conflict);
        AssertStatus(await client.ReviewAsync(id, new() { IdentityId = SupportByRoleId, Outcome = 1, Notes = "notes" }), HttpStatusCode.OK);
    }

    [Test]
    public async Task Should_require_a_permission_in_the_system_tenant_async()
    {
        foreach (var (sessionName, expected) in new[] { ((string?)null, HttpStatusCode.Unauthorized), ("tenant-administrator", HttpStatusCode.Forbidden), ("viewer", HttpStatusCode.Forbidden), ("manager", HttpStatusCode.Forbidden) })
        {
            var client = GetClient(sessionName);

            AssertStatus(await client.AuthorizeAsync(GetMessage()), expected);
            AssertStatus(await client.AddRecordsAsync(Guid.NewGuid(), new()), expected);
            AssertStatus(await client.SearchLogAsync(new()), sessionName == "viewer" ? HttpStatusCode.OK : expected);
        }
    }
}
