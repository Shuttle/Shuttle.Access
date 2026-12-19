using NUnit.Framework;
using Shuttle.Access.Application;
using Shuttle.Access.Events.Identity.v1;
using Shuttle.Recall;

namespace Shuttle.Access.Tests.Participants;

[TestFixture]
public class AllowLegacyPasswordSignInParticipantFixture
{
    private static async Task<Identity> GetIdentityAsync(FixtureEventStore eventStore, Guid id)
    {
        var identity = new Identity();

        (await eventStore.GetAsync(id)).Apply(identity);

        return identity;
    }

    private static AllowLegacyPasswordSignIn Message(Guid id)
    {
        return new(id, Guid.NewGuid(), "system");
    }

    [Test]
    public async Task Should_allow_password_sign_in_for_an_identity_registered_before_the_methods_existed_async()
    {
        var eventStore = new FixtureEventStore();
        var id = Guid.NewGuid();
        var stream = await eventStore.GetAsync(id);

        // an event written before `SignInMethods` existed
        stream.Add(new Registered { Name = "admin", RegisteredBy = "system", PasswordHash = [1, 2, 3] });

        await eventStore.SaveAsync(stream);

        Assert.That((await GetIdentityAsync(eventStore, id)).HasLegacySignInMethods, Is.True);

        var participant = new AllowLegacyPasswordSignInParticipant(eventStore);
        var message = Message(id);

        await participant.HandleAsync(message);

        var identity = await GetIdentityAsync(eventStore, id);

        Assert.That(message.Allowed, Is.True);
        Assert.That(identity.SignInMethods, Is.EqualTo(IdentitySignInMethods.All));
        Assert.That(identity.HasLegacySignInMethods, Is.False);
        Assert.That(identity.HasPassword, Is.True);

        // once only
        message = Message(id);

        await participant.HandleAsync(message);

        Assert.That(message.Allowed, Is.False);
    }

    [Test]
    public async Task Should_not_undo_sign_in_methods_that_have_been_set_async()
    {
        var eventStore = new FixtureEventStore();
        var id = Guid.NewGuid();
        var stream = await eventStore.GetAsync(id);
        var aggregate = stream.Get<Identity>();

        stream.Add(new Registered { Name = "admin", RegisteredBy = "system", PasswordHash = [1, 2, 3] });
        stream.Commit().Apply(aggregate);

        foreach (var @event in aggregate.SetSignInMethods(IdentitySignInMethods.OpenId, DateTimeOffset.UtcNow))
        {
            stream.Add(@event);
        }

        await eventStore.SaveAsync(stream);

        var message = Message(id);

        await new AllowLegacyPasswordSignInParticipant(eventStore).HandleAsync(message);

        Assert.That(message.Allowed, Is.False);
        Assert.That((await GetIdentityAsync(eventStore, id)).SignInMethods, Is.EqualTo(IdentitySignInMethods.OpenId));
    }

    [Test]
    public async Task Should_not_change_an_identity_registered_with_sign_in_methods_async()
    {
        var eventStore = new FixtureEventStore();
        var id = Guid.NewGuid();
        var stream = await eventStore.GetAsync(id);

        stream.Add(stream.Get<Identity>().Register("name", "description", [], "registered-by", true));

        await eventStore.SaveAsync(stream);

        var message = Message(id);

        await new AllowLegacyPasswordSignInParticipant(eventStore).HandleAsync(message);

        Assert.That(message.Allowed, Is.False);
        Assert.That((await GetIdentityAsync(eventStore, id)).SignInMethods, Is.EqualTo(Identity.DefaultSignInMethods));
    }
}
