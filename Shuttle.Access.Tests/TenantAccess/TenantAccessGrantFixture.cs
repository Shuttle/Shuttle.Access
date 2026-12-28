using NUnit.Framework;

namespace Shuttle.Access.Tests.TenantAccess;

[TestFixture]
public class TenantAccessGrantFixture
{
    private const string Employees = "sample://employees";
    private const string Reviews = "sample://reviews";

    // a Monday
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 8, 0, 0, TimeSpan.Zero);
    private static readonly TenantAccessActor Administrator = new(Guid.NewGuid(), "administrator");
    private static readonly TenantAccessActor Support = new(Guid.NewGuid(), "support");
    private static readonly TenantAccessActor OtherSupport = new(Guid.NewGuid(), "other-support");
    private static readonly TenantAccessOptions Options = new();
    private static readonly Guid TenantId = Guid.NewGuid();

    private static TenantAccessGrant GetGrant(int durationHours = 24)
    {
        var result = new TenantAccessGrant();

        result.Grant(TenantId, "TEST-1", "reason", [Employees], false, durationHours, Options, Now, Administrator);

        return result;
    }

    private static TenantAccessGrant GetRequest(bool isWriteAllowed = false)
    {
        var result = new TenantAccessGrant();

        result.Request(TenantId, "TEST-1", "reason", [Reviews, Employees], isWriteAllowed, 24, Options, Now, Support);

        return result;
    }

    private static TenantAccessGrant GetEmergency(string? legalBasis = null, string? legalBasisConfirmedBy = null)
    {
        var result = new TenantAccessGrant();

        result.RequestEmergency(TenantId, EmergencyAccessCategory.Security, "TEST-1", "reason", [Employees], true, 4, legalBasis, legalBasisConfirmedBy, Options, Now, Support);

        return result;
    }

    [Test]
    public void Should_not_give_access_with_a_request()
    {
        var grant = GetRequest();

        Assert.That(grant.GetStatus(Now), Is.EqualTo(TenantAccessGrantStatus.Requested));
        Assert.That(grant.ExpiresAt, Is.Null);
        Assert.That(grant.Application, Is.EqualTo("sample"));
        Assert.That(grant.Scopes, Is.EqualTo(new[] { Employees, Reviews }));
    }

    [Test]
    public void Should_expire_at_the_exact_moment()
    {
        var grant = GetGrant();

        Assert.That(grant.GetStatus(Now.AddHours(24).AddTicks(-1)), Is.EqualTo(TenantAccessGrantStatus.Active));
        Assert.That(grant.GetStatus(Now.AddHours(24)), Is.EqualTo(TenantAccessGrantStatus.Expired));
    }

    [Test]
    public void Should_approve_what_was_requested_or_less()
    {
        var grant = GetRequest(true);
        var granted = grant.Approve([Employees], false, 4, Options, Now.AddHours(1), Administrator);

        Assert.That(granted.Scopes, Is.EqualTo(new[] { Employees }));
        Assert.That(granted.IsWriteAllowed, Is.False);
        Assert.That(granted.ExpiresAt, Is.EqualTo(Now.AddHours(5)));
        Assert.That(granted.ReviewDueAt, Is.Null);
        Assert.That(grant.GetStatus(Now.AddHours(1)), Is.EqualTo(TenantAccessGrantStatus.Active));
    }

    [Test]
    public void Should_not_approve_more_than_was_requested()
    {
        var grant = GetRequest();

        Assert.That(() => grant.Approve([Employees, "sample://team"], false, 24, Options, Now, Administrator), Throws.TypeOf<DomainException>());
        Assert.That(() => grant.Approve([Employees], true, 24, Options, Now, Administrator), Throws.TypeOf<DomainException>());
        Assert.That(() => grant.Approve([Employees], false, 72, Options, Now, Administrator), Throws.TypeOf<DomainException>());
        Assert.That(grant.GetStatus(Now), Is.EqualTo(TenantAccessGrantStatus.Requested));
    }

    [Test]
    public void Should_not_decide_on_a_request_more_than_once_or_after_it_has_lapsed()
    {
        var approved = GetRequest();

        approved.Approve([Employees], false, 24, Options, Now, Administrator);

        Assert.That(() => approved.Decline(Now, Administrator), Throws.TypeOf<DomainException>());
        Assert.That(() => approved.Approve([Employees], false, 24, Options, Now, Administrator), Throws.TypeOf<DomainException>());

        var declined = GetRequest();

        declined.Decline(Now, Administrator);

        Assert.That(declined.GetStatus(Now), Is.EqualTo(TenantAccessGrantStatus.Declined));
        Assert.That(() => declined.Approve([Employees], false, 24, Options, Now, Administrator), Throws.TypeOf<DomainException>());

        var lapsed = GetRequest();

        Assert.That(lapsed.GetStatus(Now.AddDays(7)), Is.EqualTo(TenantAccessGrantStatus.Lapsed));
        Assert.That(() => lapsed.Approve([Employees], false, 24, Options, Now.AddDays(7), Administrator), Throws.TypeOf<DomainException>());
    }

    [Test]
    public void Should_only_revoke_an_active_grant()
    {
        var grant = GetGrant();

        Assert.That(grant.Revoke(Now.AddHours(1), Administrator), Is.Not.Null);
        Assert.That(grant.GetStatus(Now.AddHours(1)), Is.EqualTo(TenantAccessGrantStatus.Revoked));
        Assert.That(grant.Revoke(Now.AddHours(2), Administrator), Is.Null, "It has to be safe to retry.");
        Assert.That(grant.RevokedAt, Is.EqualTo(Now.AddHours(1)));

        Assert.That(() => GetRequest().Revoke(Now, Administrator), Throws.TypeOf<DomainException>());
        Assert.That(() => GetGrant().Revoke(Now.AddHours(24), Administrator), Throws.TypeOf<DomainException>());
    }

    [TestCase("", "reason", Employees, 24)]
    [TestCase("TEST-1", " ", Employees, 24)]
    [TestCase("TEST-1", "reason", "", 24)]
    [TestCase("TEST-1", "reason", "employees", 24)]
    [TestCase("TEST-1", "reason", "Sample://Employees", 24)]
    [TestCase("TEST-1", "reason", "sample://*", 24)]
    [TestCase("TEST-1", "reason", Employees, 0)]
    [TestCase("TEST-1", "reason", Employees, 5)]
    [TestCase("TEST-1", "reason", Employees, 169)]
    public void Should_reject_invalid_values(string ticketReference, string reason, string scope, int durationHours)
    {
        Assert.That(() => new TenantAccessGrant().Grant(TenantId, ticketReference, reason, [scope], false, durationHours, Options, Now, Administrator), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void Should_reject_no_scopes_and_scopes_of_more_than_one_application()
    {
        Assert.That(() => new TenantAccessGrant().Grant(TenantId, "TEST-1", "reason", [], false, 24, Options, Now, Administrator), Throws.InstanceOf<ArgumentException>());
        Assert.That(() => new TenantAccessGrant().Grant(TenantId, "TEST-1", "reason", [Employees, "other://employees"], false, 24, Options, Now, Administrator), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void Should_use_the_configured_durations_instead_of_the_defaults()
    {
        var options = new TenantAccessOptions { DurationHours = [2] };

        Assert.That(() => new TenantAccessGrant().Grant(TenantId, "TEST-1", "reason", [Employees], false, 2, options, Now, Administrator), Throws.Nothing);
        Assert.That(() => new TenantAccessGrant().Grant(TenantId, "TEST-1", "reason", [Employees], false, 24, options, Now, Administrator), Throws.InstanceOf<ArgumentException>());
        // the choices may have been changed since the request
        Assert.That(() => GetRequest().Approve([Employees], false, 24, options, Now, Administrator), Throws.InstanceOf<ArgumentException>());
    }

    [Test]
    public void Should_require_different_people_for_an_emergency()
    {
        var grant = GetEmergency();

        // a different name does not make it a different person
        Assert.That(() => grant.Approve([Employees], true, 4, Options, Now, Support with { IdentityName = "renamed" }), Throws.TypeOf<DomainException>());
        Assert.That(() => grant.Activate(Options, Now, OtherSupport), Throws.TypeOf<DomainException>());

        grant.Approve([Employees], true, 4, Options, Now, OtherSupport);

        var endedAt = Now.AddHours(4);

        Assert.That(() => grant.Review(EmergencyAccessReviewOutcome.Justified, "notes", Now, new(Guid.NewGuid(), "reviewer")), Throws.TypeOf<DomainException>(), "It has not ended yet.");
        Assert.That(() => grant.Review(EmergencyAccessReviewOutcome.Justified, "notes", endedAt, Support), Throws.TypeOf<DomainException>());
        Assert.That(() => grant.Review(EmergencyAccessReviewOutcome.Justified, "notes", endedAt, OtherSupport), Throws.TypeOf<DomainException>());
        Assert.That(() => grant.Review(EmergencyAccessReviewOutcome.Justified, "notes", endedAt, new(Guid.NewGuid(), "reviewer")), Throws.Nothing);
        Assert.That(() => grant.Review(EmergencyAccessReviewOutcome.Justified, "notes", endedAt, new(Guid.NewGuid(), "reviewer")), Throws.TypeOf<DomainException>());
    }

    [Test]
    public void Should_only_be_able_to_start_an_emergency_without_approval_for_a_short_time()
    {
        var granted = GetEmergency().Activate(Options, Now, Support);

        Assert.That(granted.IsUnapproved, Is.True);
        Assert.That(granted.ExpiresAt, Is.EqualTo(Now.AddHours(1)));
    }

    [Test]
    public void Should_only_treat_emergency_access_as_such()
    {
        var grant = GetGrant();
        var request = GetRequest();

        Assert.That(() => request.Activate(Options, Now, Support), Throws.TypeOf<DomainException>());
        Assert.That(() => grant.Review(EmergencyAccessReviewOutcome.Justified, "notes", Now.AddDays(2), OtherSupport), Throws.TypeOf<DomainException>());
        Assert.That(() => grant.ReleaseNotification(Now, OtherSupport), Throws.TypeOf<DomainException>());
        Assert.That(() => grant.RecordReviewAlert(Now.AddDays(100)), Throws.TypeOf<DomainException>());
        Assert.That(() => new TenantAccessGrant().Grant(TenantId, "TEST-1", "reason", [Employees], false, 1, Options, Now, Administrator), Throws.InstanceOf<ArgumentException>(), "1 hour is only available for an emergency.");
    }

    [Test]
    public void Should_count_the_working_days_after_the_access_has_ended()
    {
        var grant = GetEmergency();

        grant.Approve([Employees], true, 4, Options, Now, OtherSupport);

        // Monday 12:00 to the next Monday
        Assert.That(grant.ReviewDueAt, Is.EqualTo(Now.AddDays(7).AddHours(4)));

        grant.Revoke(Now.AddHours(1), Support);

        Assert.That(grant.ReviewDueAt, Is.EqualTo(Now.AddDays(7).AddHours(1)));
        Assert.That(() => grant.RecordReviewAlert(Now.AddDays(7)), Throws.TypeOf<DomainException>());
        Assert.That(() => grant.RecordReviewAlert(Now.AddDays(7).AddHours(1)), Throws.Nothing);
        Assert.That(() => grant.RecordReviewAlert(Now.AddDays(8)), Throws.TypeOf<DomainException>(), "The alert is only sent once.");
    }

    [Test]
    public void Should_only_be_visible_to_the_tenant_when_it_may_be_told()
    {
        Assert.That(GetRequest().IsVisibleToTenant, Is.True);
        Assert.That(GetEmergency().IsVisibleToTenant, Is.False, "There has not been any access.");
        Assert.That(() => GetEmergency("a law"), Throws.InstanceOf<ArgumentException>(), "The person who confirmed it is required.");

        var grant = GetEmergency("a law", "a lawyer");

        grant.Approve([Employees], true, 4, Options, Now, OtherSupport);

        Assert.That(grant.IsVisibleToTenant, Is.False);

        grant.ReleaseNotification(Now, Support);

        Assert.That(grant.IsVisibleToTenant, Is.True);
        Assert.That(() => grant.ReleaseNotification(Now, Support), Throws.TypeOf<DomainException>());
    }
}
