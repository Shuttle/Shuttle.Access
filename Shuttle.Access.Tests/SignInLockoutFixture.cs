using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace Shuttle.Access.Tests;

[TestFixture]
public class SignInLockoutFixture
{
    private static SignInLockout GetLockout(FixtureTimeProvider timeProvider)
    {
        return new(
            Options.Create(new AccessOptions { SignInMaxFailedAttempts = 3, SignInLockoutDuration = TimeSpan.FromMinutes(15) }),
            new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())),
            timeProvider);
    }

    [Test]
    public async Task Should_lock_out_after_the_maximum_number_of_failures_async()
    {
        var timeProvider = new FixtureTimeProvider(DateTimeOffset.UtcNow);
        var lockout = GetLockout(timeProvider);

        await lockout.RegisterFailureAsync("someone");
        await lockout.RegisterFailureAsync("SomeOne");

        Assert.That(await lockout.IsLockedOutAsync("someone"), Is.False);

        await lockout.RegisterFailureAsync("someone ");

        Assert.That(await lockout.IsLockedOutAsync("someone"), Is.True, "Identity names are compared case-insensitively and trimmed.");
        Assert.That(await lockout.IsLockedOutAsync("someone-else"), Is.False);
    }

    [Test]
    public async Task Should_release_the_lockout_once_the_duration_has_elapsed_async()
    {
        var timeProvider = new FixtureTimeProvider(DateTimeOffset.UtcNow);
        var lockout = GetLockout(timeProvider);

        for (var i = 0; i < 3; i++)
        {
            await lockout.RegisterFailureAsync("someone");
        }

        Assert.That(await lockout.IsLockedOutAsync("someone"), Is.True);

        timeProvider.Advance(TimeSpan.FromMinutes(16));

        Assert.That(await lockout.IsLockedOutAsync("someone"), Is.False);
    }

    [Test]
    public async Task Should_clear_failures_on_reset_async()
    {
        var timeProvider = new FixtureTimeProvider(DateTimeOffset.UtcNow);
        var lockout = GetLockout(timeProvider);

        await lockout.RegisterFailureAsync("someone");
        await lockout.RegisterFailureAsync("someone");
        await lockout.ResetAsync("someone");
        await lockout.RegisterFailureAsync("someone");

        Assert.That(await lockout.IsLockedOutAsync("someone"), Is.False);
    }
}
