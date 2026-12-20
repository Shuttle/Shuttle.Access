using Microsoft.Extensions.Options;
using NUnit.Framework;
using Shuttle.Access.AspNetCore;

namespace Shuttle.Access.Tests;

[TestFixture]
public class RevokedSessionStoreFixture
{
    private class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow()
        {
            return Now;
        }
    }

    private static readonly DateTimeOffset Start = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void Should_refuse_a_revoked_session_until_the_retention_has_passed()
    {
        var timeProvider = new FixedTimeProvider(Start);
        var store = new RevokedSessionStore(Options.Create(new AccessAuthorizationOptions { RevokedSessionRetention = TimeSpan.FromHours(1) }), timeProvider);
        var sessionId = Guid.NewGuid();

        Assert.That(store.IsRevoked(sessionId, Start), Is.False);

        store.Revoke(sessionId);

        Assert.That(store.IsRevoked(sessionId, Start), Is.True);
        Assert.That(store.IsRevoked(Guid.NewGuid(), Start), Is.False);

        timeProvider.Now = Start.AddHours(1).AddSeconds(1);

        Assert.That(store.IsRevoked(sessionId, Start), Is.False);
    }

    [Test]
    public void Should_refuse_every_token_issued_before_all_sessions_were_revoked()
    {
        var timeProvider = new FixedTimeProvider(Start);
        var store = new RevokedSessionStore(Options.Create(new AccessAuthorizationOptions { RevokedSessionRetention = TimeSpan.FromHours(1) }), timeProvider);

        store.RevokeAll();

        Assert.That(store.IsRevoked(Guid.NewGuid(), Start.AddMinutes(-5)), Is.True);
        Assert.That(store.IsRevoked(Guid.NewGuid(), Start.AddMinutes(1)), Is.False);
    }
}
