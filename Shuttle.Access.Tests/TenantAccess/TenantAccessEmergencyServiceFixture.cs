using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using Shuttle.Access.AspNetCore;
using Shuttle.Access.RestClient;
using Shuttle.Access.TenantAccess;
using Contracts = Shuttle.Access.WebApi.Contracts.v1;

namespace Shuttle.Access.Tests.TenantAccess;

/// <summary>
///     The steps of emergency access against the actual endpoints of Shuttle.Access.
/// </summary>
[TestFixture]
public class TenantAccessEmergencyServiceFixture : TenantAccessEndpointFixtureBase
{
    private FixtureAlertService _alertService = null!;
    private TenantAccessClient _client = null!;

    [SetUp]
    public void SetUpServices()
    {
        _client = new(NullLogger<TenantAccessClient>.Instance, new AccessClient(new() { BaseAddress = new(App.Urls.First()), DefaultRequestHeaders = { Authorization = new("Fixture", "application") } }), Options.Create(new TenantAccessApplicationOptions { Application = "sample" }));
        _alertService = new(_client);
    }

    private TenantAccessEmergencyService GetService(Guid identityId, string name)
    {
        return new(new SessionContext { Session = new() { IdentityId = identityId, IdentityName = name }, TenantId = SystemTenantId }, Options.Create(new AccessOptions()), _client, _alertService);
    }

    private TenantAccessEmergencyService Support => GetService(SupportId, "support");
    private TenantAccessEmergencyService OtherSupport => GetService(OtherSupportId, "other-support");

    // the identity is that of the session, whatever the message contains
    private static Contracts.RequestEmergencyTenantAccess GetMessage()
    {
        var message = Get<Contracts.RequestEmergencyTenantAccess>(OtherSupportId, isWriteAllowed: true, durationHours: 4);

        message.Category = (int)EmergencyAccessCategory.Security;

        return message;
    }

    private async Task<Contracts.TenantAccessGrant> GetAsync(Guid id)
    {
        return (await _client.FindAsync(id, true))!;
    }

    private static async Task AssertRejectedAsync(int statusCode, Func<Task> action)
    {
        Assert.That((await Assert.ThrowsAsync<TenantAccessRejectedException>(() => action()))!.StatusCode, Is.EqualTo(statusCode));
    }

    [Test]
    public async Task Should_alert_before_access_starts_with_approval_async()
    {
        var id = await Support.RequestAsync(GetMessage());

        Assert.That((await GetAsync(id)).RequestedBy, Is.EqualTo("support"));

        await OtherSupport.ApproveAsync(id, new() { IsWriteAllowed = false, DurationHours = 2 });

        Assert.That(_alertService.Alerts.Select(item => item.Alert), Is.EqualTo(new[] { TenantAccessAlert.Requested, TenantAccessAlert.Started }));
        Assert.That(_alertService.Alerts[0].CategoryName, Is.EqualTo("Security"));
        Assert.That(_alertService.Alerts[0].IsWriteAllowed, Is.True);

        // what is approved, while there was no access yet
        Assert.That(_alertService.Alerts[1].IsWriteAllowed, Is.False);
        Assert.That(_alertService.Alerts[1].DurationHours, Is.EqualTo(2));
        Assert.That(_alertService.Alerts[1].Status, Is.EqualTo((int)TenantAccessGrantStatus.Requested));

        var tenantAccessGrant = await GetAsync(id);

        Assert.That(tenantAccessGrant.Status, Is.EqualTo((int)TenantAccessGrantStatus.Active));
        Assert.That(tenantAccessGrant.GrantedBy, Is.EqualTo("other-support"));
        Assert.That(tenantAccessGrant.IsUnapproved, Is.False);
    }

    [Test]
    public async Task Should_alert_before_access_starts_without_approval_async()
    {
        var id = await Support.RequestAsync(GetMessage());

        await Support.ActivateAsync(id);

        Assert.That(_alertService.Alerts[1].IsUnapproved, Is.True);
        Assert.That(_alertService.Alerts[1].Status, Is.EqualTo((int)TenantAccessGrantStatus.Requested));

        var tenantAccessGrant = await GetAsync(id);

        Assert.That(tenantAccessGrant.Status, Is.EqualTo((int)TenantAccessGrantStatus.Active));
        Assert.That(tenantAccessGrant.IsUnapproved, Is.True);
        Assert.That(tenantAccessGrant.DurationHours, Is.EqualTo(1));
    }

    [Test]
    public async Task Should_not_change_anything_when_the_alert_fails_async()
    {
        var id = await Support.RequestAsync(GetMessage());

        _alertService.IsFailing = true;

        await Assert.ThrowsAsync<TenantAccessAlertException>(() => Support.RequestAsync(GetMessage()));
        await Assert.ThrowsAsync<TenantAccessAlertException>(() => Support.ActivateAsync(id));
        await Assert.ThrowsAsync<TenantAccessAlertException>(() => OtherSupport.ApproveAsync(id, new()));

        var tenantAccessGrant = (await _client.SearchAsync(new() { ShouldIncludeInactive = true, ShouldIncludeInternal = true })).Single();

        Assert.That(tenantAccessGrant.Id, Is.EqualTo(id));
        Assert.That(tenantAccessGrant.Status, Is.EqualTo((int)TenantAccessGrantStatus.Requested));
    }

    [Test]
    public async Task Should_not_alert_about_a_request_that_is_not_valid_async()
    {
        foreach (var change in new Action<Contracts.RequestEmergencyTenantAccess>[]
                 {
                     item => item.TenantId = Guid.Empty, item => item.TenantId = SystemTenantId, item => item.Category = 0, item => item.TicketReference = " ", item => item.Reason = "",
                     item => item.Scopes = [], item => item.DurationHours = 0, item => item.LegalBasis = "basis", item => item.LegalBasisConfirmedBy = "lawyer"
                 })
        {
            var message = GetMessage();

            change(message);

            await AssertRejectedAsync(400, () => Support.RequestAsync(message));
        }

        Assert.That(_alertService.Alerts, Is.Empty);
    }

    [Test]
    public async Task Should_not_alert_about_a_step_that_is_not_available_async()
    {
        var id = await Support.RequestAsync(GetMessage());
        var requestId = await RequestAsync();

        _alertService.Alerts.Clear();

        await AssertRejectedAsync(409, () => Support.ApproveAsync(id, new()));
        await AssertRejectedAsync(409, () => OtherSupport.ActivateAsync(id));
        await AssertRejectedAsync(404, () => OtherSupport.ApproveAsync(Guid.NewGuid(), new()));

        // a request to the tenant is not decided on by the system tenant
        await AssertRejectedAsync(404, () => OtherSupport.ApproveAsync(requestId, new()));

        await _client.DeclineAsync(id, OtherSupportId);

        await AssertRejectedAsync(409, () => OtherSupport.ApproveAsync(id, new()));
        await AssertRejectedAsync(409, () => Support.ActivateAsync(id));

        Assert.That(_alertService.Alerts, Is.Empty);
    }

    [Test]
    public async Task Should_alert_once_when_a_review_is_overdue_async()
    {
        var id = await Support.RequestAsync(GetMessage());

        await Support.ActivateAsync(id);

        var service = new TenantAccessReviewAlertService(NullLogger<TenantAccessReviewAlertService>.Instance, _client, _alertService, Clock);

        _alertService.Alerts.Clear();

        Clock.Advance(TimeSpan.FromHours(2));
        await service.AlertAsync();

        Assert.That(_alertService.Alerts, Is.Empty);

        Clock.Advance(TimeSpan.FromDays(14));

        // tried again when it fails
        _alertService.IsFailing = true;
        await service.AlertAsync();
        _alertService.IsFailing = false;

        await service.AlertAsync();
        await service.AlertAsync();

        Assert.That(_alertService.Alerts.Select(item => (item.Id, item.Alert)), Is.EqualTo(new[] { (id, TenantAccessAlert.ReviewOverdue) }));
    }

    // keeps what the grant was like, according to Shuttle.Access, when the alert was sent
    private class FixtureAlertService(ITenantAccessClient client) : ITenantAccessAlertService
    {
        public List<SentAlert> Alerts { get; } = [];
        public bool IsFailing { get; set; }

        public async Task SendAsync(Contracts.TenantAccessGrant tenantAccessGrant, TenantAccessAlert alert, CancellationToken cancellationToken = default)
        {
            if (IsFailing)
            {
                throw new TenantAccessAlertException("There is nobody to alert.");
            }

            var status = tenantAccessGrant.Id == Guid.Empty ? 0 : (await client.FindAsync(tenantAccessGrant.Id, true, cancellationToken))!.Status;

            Alerts.Add(new(alert, tenantAccessGrant.Id, tenantAccessGrant.CategoryName, tenantAccessGrant.IsWriteAllowed, tenantAccessGrant.IsUnapproved, tenantAccessGrant.DurationHours, status));
        }
    }

    private record SentAlert(TenantAccessAlert Alert, Guid Id, string? CategoryName, bool IsWriteAllowed, bool IsUnapproved, int DurationHours, int Status);
}
