using Microsoft.Extensions.Options;
using Moq;
using NUnit.Framework;
using Shuttle.Access.Application;
using Shuttle.Access.Events.Identity.v1;
using PasswordSet = Shuttle.Access.Events.Identity.v1.PasswordSet;

namespace Shuttle.Access.Tests.Participants;

[TestFixture]
public class ChangePasswordParticipantFixture
{
    [Test]
    public async Task Should_be_able_to_change_password_async()
    {
        var changePassword = ChangePassword.UseToken(Guid.NewGuid(), "new-password", Guid.NewGuid(), "audit-identity-name");
        var eventStore = new FixtureEventStore();
        var sessionQuery = new Mock<ISessionQuery>();
        var hashingService = new HashingService(Options.Create(new AccessOptions()));
        var sessionTokenHash = Convert.ToHexString(hashingService.Sha256(changePassword.Token!.Value.ToString("D")));

        var session = new Query.Session { Tokens = [new() {TokenHash = sessionTokenHash}] };

        sessionQuery.Setup(m => m.SearchAsync(It.IsAny<Query.Session.Specification>(), CancellationToken.None)).ReturnsAsync([session]);

        var participant = new ChangePasswordParticipant(hashingService, sessionQuery.Object, eventStore);

        (await eventStore.GetAsync(session.IdentityId)).Add(new Registered
        {
            Activated = true,
            DateRegistered = DateTimeOffset.Now,
            Name = "user",
            SignInMethods = IdentitySignInMethods.All
        }).Commit();

        await participant.HandleAsync(changePassword, CancellationToken.None);

        var @event = eventStore.FindEvent<PasswordSet>(session.IdentityId);

        Assert.That(@event, Is.Not.Null);
        Assert.That(hashingService.VerifyPassword(@event!.PasswordHash, changePassword.NewPassword), Is.EqualTo(PasswordVerificationResult.Success));
    }
}