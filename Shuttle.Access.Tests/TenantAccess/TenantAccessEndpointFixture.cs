using System.Net;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Contracts = Shuttle.Access.WebApi.Contracts.v1;

namespace Shuttle.Access.Tests.TenantAccess;

[TestFixture]
public class TenantAccessEndpointFixture : TenantAccessEndpointFixtureBase
{
    [Test]
    public async Task Should_giveApprove_and_revoke_access_async()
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
    public async Task Should_keepApplications_apart_async()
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
    public async Task ShouldApprove_and_review_an_emergency_async()
    {
        var client = GetClient("application");
        var id = await RequestEmergencyAsync("a law", "a lawyer");

        AssertStatus(await client.GetAsync(id), HttpStatusCode.NotFound);
        AssertStatus(await client.ApproveAsync(id, new() { IdentityId = AdministratorId }), HttpStatusCode.Forbidden);
        AssertStatus(await client.ApproveAsync(id, new() { IdentityId = SupportId }), HttpStatusCode.Conflict);
        AssertStatus(await client.ApproveAsync(id, new() { IdentityId = OtherSupportId }), HttpStatusCode.OK);
        AssertStatus(await client.RevokeAsync(id, By(AdministratorId)), HttpStatusCode.NotFound);

        Assert.That((await client.SearchAsync(new() { TenantId = TenantId, ShouldIncludeInactive = true })).Content, Is.Empty);

        Clock.Advance(TimeSpan.FromHours(4));

        AssertStatus(await client.RecordReviewAlertAsync(id), HttpStatusCode.Conflict);
        AssertStatus(await client.ReviewAsync(id, new() { IdentityId = OtherSupportId, Outcome = 1, Notes = "notes" }), HttpStatusCode.Conflict);
        AssertStatus(await client.ReviewAsync(id, new() { IdentityId = ReviewerId, Outcome = 3, Notes = "notes" }), HttpStatusCode.BadRequest);

        Clock.Advance(TimeSpan.FromDays(7));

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
    public async Task Should_start_an_emergency_withoutApproval_async()
    {
        var client = GetClient("application");
        var id = await RequestEmergencyAsync();

        AssertStatus(await client.ActivateAsync(id, By(OtherSupportId)), HttpStatusCode.Conflict);
        AssertStatus(await client.ActivateAsync(id, By(SupportId)), HttpStatusCode.OK);

        var grant = await GetGrantAsync(id);

        Assert.That(grant.IsUnapproved, Is.True);
        Assert.That(grant.ExpiresAt, Is.EqualTo(Clock.Now.AddHours(1)));
    }

    [Test]
    public async Task Should_be_able_to_register_the_scopes_each_time_theApplication_starts_async()
    {
        var client = GetClient("application");

        AssertStatus(await client.RegisterScopesAsync(new() { Scopes = [new() { Name = Employees, Description = "Employees", IsWriteAvailable = true }] }), HttpStatusCode.OK);
        AssertStatus(await client.RegisterScopesAsync(new() { Scopes = [new() { Name = Employees, Description = "Changed" }] }), HttpStatusCode.OK);
        AssertStatus(await client.RegisterScopesAsync(new() { Scopes = [new() { Name = Employees, Description = "Changed" }, new() { Name = "other://area", Description = "Area" }] }), HttpStatusCode.BadRequest);
        AssertStatus(await client.RegisterScopesAsync(new()), HttpStatusCode.BadRequest);

        using var scope = App.Services.CreateScope();

        var scopes = (await scope.ServiceProvider.GetRequiredService<ITenantAccessScopeQuery>().SearchAsync(new())).ToList();

        Assert.That(scopes.Select(item => item.Name), Is.EqualTo(new[] { Audit, Employees }));
        Assert.That(scopes.Last().Description, Is.EqualTo("Changed"));
        Assert.That(scopes.Last().IsWriteAvailable, Is.False);
    }
}
