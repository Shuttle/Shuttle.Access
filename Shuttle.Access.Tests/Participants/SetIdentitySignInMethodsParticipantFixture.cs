using Shuttle.Recall;
using NUnit.Framework;
using Shuttle.Access.Application;
using Shuttle.Access.Events.Identity.v1;

namespace Shuttle.Access.Tests.Participants;

[TestFixture]
public class SetIdentitySignInMethodsParticipantFixture
{
    [Test]
    public async Task Should_set_the_sign_in_methods_and_remove_the_password_and_authenticator_async()
    {
        var eventStore = new FixtureEventStore();
        var id = Guid.NewGuid();
        var stream = await eventStore.GetAsync(id);
        var aggregate = stream.Get<Identity>();

        stream.Add(aggregate.Register("name", "description", [1, 2, 3], "registered-by", true, IdentitySignInMethods.All));
        stream.Add(aggregate.RegisterAuthenticator("protected-secret", ["hash-1"], DateTimeOffset.UtcNow));

        await eventStore.SaveAsync(stream);

        var participant = new SetIdentitySignInMethodsParticipant(eventStore);

        await participant.HandleAsync(new SetIdentitySignInMethods(id, IdentitySignInMethods.OAuth, Guid.NewGuid(), "audit-identity-name"));

        var identity = new Identity();

        (await eventStore.GetAsync(id)).Apply(identity);

        Assert.That(identity.SignInMethods, Is.EqualTo(IdentitySignInMethods.OAuth));
        Assert.That(identity.HasPassword, Is.False);
        Assert.That(identity.HasAuthenticator, Is.False);
        Assert.That(eventStore.FindEvent<PasswordRemoved>(id), Is.Not.Null);

        // unchanged: nothing to do
        await participant.HandleAsync(new SetIdentitySignInMethods(id, IdentitySignInMethods.OAuth, Guid.NewGuid(), "audit-identity-name"));
    }
}
