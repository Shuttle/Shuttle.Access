using Microsoft.Extensions.Options;
using Moq;
using NUnit.Framework;
using Shuttle.Access.Application;

namespace Shuttle.Access.Tests.Participants;

[TestFixture]
public class RegisterSessionParticipantFixture
{
    private readonly Guid _tenantId = Guid.NewGuid();
    private const string IdentityName = "some-identity";

    [Test]
    public void Should_not_be_able_to_register_a_session_when_no_registration_type_has_been_set()
    {
        var message = new SessionRequest(IdentityName);
        var participant = new SessionRequestParticipant(Options.Create(new AccessOptions()), new Mock<IAuthenticationService>().Object, new HashingService(), new Mock<ISessionQuery>().Object, new Mock<IIdentityQuery>().Object);

        Assert.That(async () => await participant.HandleAsync(message, It.IsAny<CancellationToken>()), Throws.Exception);
    }

    [Test]
    public void Should_be_able_to_register_a_session_using_a_password()
    {
        var message = new SessionRequest(IdentityName).UsePassword("some_password");
        var authenticationService = new Mock<IAuthenticationService>();

        authenticationService.Setup(m => m.AuthenticateAsync(IdentityName, "some_password", It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(AuthenticationResult.Success);

        var identityQuery = MockIdentitySearchAsync();
        var sessionQuery = MockSessionSearchAsync(out _);

        identityQuery.Setup(m => m.IdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(ValueTask.FromResult(Guid.NewGuid()));

        var participant = new SessionRequestParticipant(Options.Create(new AccessOptions()), authenticationService.Object, new HashingService(), sessionQuery.Object, identityQuery.Object);

        Assert.That(async () => await participant.HandleAsync(message, It.IsAny<CancellationToken>()), Throws.Nothing);
        Assert.That(message.HasSession, Is.True);
        Assert.That(message.Session!.SignInName, Is.EqualTo(IdentityName));
    }

    [Test]
    public void Should_be_able_to_register_a_session_using_a_token()
    {
        var hashingService = new HashingService();
        var sessionToken = Guid.NewGuid();
        var message = new SessionRequest(IdentityName).UseSessionToken(sessionToken);

        var identityQuery = MockIdentitySearchAsync();
        var sessionQuery = MockSessionSearchAsync(out _);

        var participant = new SessionRequestParticipant(Options.Create(new AccessOptions()), new Mock<IAuthenticationService>().Object, hashingService, sessionQuery.Object, identityQuery.Object);

        Assert.That(async () => await participant.HandleAsync(message, It.IsAny<CancellationToken>()), Throws.Nothing);
        Assert.That(message.HasSession, Is.True);
    }

    private Mock<IIdentityQuery> MockIdentitySearchAsync(bool activated = true)
    {
        var result = new Mock<IIdentityQuery>();

        result.Setup(m => m.SearchAsync(It.IsAny<Query.Identity.Specification>(), It.IsAny<CancellationToken>())).Returns(Task.FromResult(new[] { new Query.Identity
        {
            Id = Guid.NewGuid(),
            DateActivated = activated ? DateTimeOffset.UtcNow : null,
            Tenants = [new()
            {
                Id = _tenantId,
                Status = TenantStatus.Active
            }]
        } }.AsEnumerable()));

        return result;
    }
    private Mock<ISessionQuery> MockSessionSearchAsync(out Query.Session session)
    {
        var result = new Mock<ISessionQuery>();
        var now = DateTimeOffset.UtcNow;

        var instance = new Query.Session
        {
            Id = Guid.NewGuid(),
            IdentityId = Guid.NewGuid(),
            DateRegistered = now,
            ExpiryDate = now.AddMinutes(5)
        };

        session = instance;

        result.Setup(m => m.SearchAsync(It.IsAny<Query.Session.Specification>(), It.IsAny<CancellationToken>())).Returns(Task.FromResult(new[] { instance }.AsEnumerable()));

        return result;
    }

    [Test]
    public void Should_be_able_to_register_a_session_using_direct_registration()
    {
        var message = new SessionRequest(IdentityName).UseDirect();

        var identityQuery = MockIdentitySearchAsync();
        var sessionQuery = MockSessionSearchAsync(out _);

        identityQuery.Setup(m => m.IdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(ValueTask.FromResult(Guid.NewGuid()));

        var participant = new SessionRequestParticipant(Options.Create(new AccessOptions()), new Mock<IAuthenticationService>().Object, new HashingService(), sessionQuery.Object, identityQuery.Object);

        Assert.That(async () => await participant.HandleAsync(message, It.IsAny<CancellationToken>()), Throws.Nothing);
        Assert.That(message.HasSession, Is.True);
        Assert.That(message.Session!.SignInName, Is.EqualTo(IdentityName));
    }

    [Test]
    public void Should_be_able_to_register_a_new_session()
    {
        var message = new SessionRequest(IdentityName).UseDirect();

        var identityQuery = MockIdentitySearchAsync();
        var sessionQuery = MockSessionSearchAsync(out _);

        identityQuery.Setup(m => m.IdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(ValueTask.FromResult(Guid.NewGuid()));

        var participant = new SessionRequestParticipant(Options.Create(new AccessOptions()), new Mock<IAuthenticationService>().Object, new HashingService(), sessionQuery.Object, identityQuery.Object);

        Assert.That(async () => await participant.HandleAsync(message, It.IsAny<CancellationToken>()), Throws.Nothing);
        Assert.That(message.HasSession, Is.True);

        sessionQuery.Verify(m => m.SaveAsync(It.IsAny<Query.Session>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public void Should_not_register_a_session_for_an_identity_that_has_not_been_activated([Values(SessionRequestType.Password, SessionRequestType.Token, SessionRequestType.Direct)] SessionRequestType requestType)
    {
        var token = Guid.NewGuid();
        var message = new SessionRequest(IdentityName);

        switch (requestType)
        {
            case SessionRequestType.Password:
            {
                message.UsePassword("some_password");
                break;
            }
            case SessionRequestType.Token:
            {
                message.UseSessionToken(token);
                break;
            }
            default:
            {
                message.UseDirect();
                break;
            }
        }

        var authenticationService = new Mock<IAuthenticationService>();

        authenticationService.Setup(m => m.AuthenticateAsync(IdentityName, "some_password", It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(AuthenticationResult.Success);

        var identityQuery = MockIdentitySearchAsync(false);
        var sessionQuery = MockSessionSearchAsync(out var session);

        session.Tokens = [new() { TokenHash = Convert.ToHexString(new HashingService().Sha256($"{token:D}")), ExpiryDate = DateTimeOffset.UtcNow.AddMinutes(5) }];

        var participant = new SessionRequestParticipant(Options.Create(new AccessOptions()), authenticationService.Object, new HashingService(), sessionQuery.Object, identityQuery.Object);

        Assert.ThatAsync(async () => await participant.HandleAsync(message, CancellationToken.None), Throws.Nothing);
        Assert.That(message.Result, Is.EqualTo(SessionRequestResult.Forbidden));
        Assert.That(message.HasSession, Is.False);

        sessionQuery.Verify(m => m.SaveAsync(It.IsAny<Query.Session>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public void Should_be_able_to_renew_a_session()
    {
        var token = Guid.NewGuid();
        var tokenHash = Convert.ToHexString(new HashingService().Sha256($"{token:D}"));
        var message = new SessionRequest(IdentityName).UseSessionToken(token);

        var identityQuery = MockIdentitySearchAsync();
        var sessionQuery = MockSessionSearchAsync(out var session);

        session.Tokens = [new(){ TokenHash = tokenHash, ExpiryDate = DateTimeOffset.UtcNow.AddMinutes(5)}];
        session.SignInName = "an-alternate-name";

        var participant = new SessionRequestParticipant(Options.Create(new AccessOptions()), new Mock<IAuthenticationService>().Object, new HashingService(), sessionQuery.Object, identityQuery.Object);

        Assert.ThatAsync(async () => await participant.HandleAsync(message, It.IsAny<CancellationToken>()), Throws.Nothing);
        Assert.That(message.HasSession, Is.True);

        sessionQuery.Verify(m => m.SaveAsync(It.IsAny<Query.Session>(), It.IsAny<CancellationToken>()), Times.Once);

        Assert.That(message.Session!.Tokens.First().TokenHash, Is.EqualTo(tokenHash));
        Assert.That(message.Session!.SignInName, Is.EqualTo("an-alternate-name"));
    }
}