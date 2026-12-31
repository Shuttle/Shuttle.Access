using System.Net;
using Moq;
using NUnit.Framework;
using Shuttle.Access.Application;
using Shuttle.Access.Query;
using Shuttle.Mediator;

namespace Shuttle.Access.Tests.Integration.WebApi.v1;

public class SessionsFixture
{
    [Test]
    public async Task Should_not_be_able_to_delete_all_sessions_outside_the_system_tenant_async()
    {
        var factory = new FixtureWebApplicationFactory(tenantId: Guid.NewGuid());

        var response = await factory.GetAccessClient().Sessions.DeleteAsync();

        Assert.That(response, Is.Not.Null);
        Assert.That(response.IsSuccessStatusCode, Is.False);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        factory.Bus.Verify(m => m.PublishAsync(It.IsAny<object>(), null, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Should_be_able_to_get_a_session_using_the_token_async()
    {
        var factory = new FixtureWebApplicationFactory();

        var session = new Session
        {
            Id = Guid.NewGuid(),
            IdentityId = Guid.NewGuid(),
            IdentityName = "identity",
            IdentityDescription = "identity-description",
            Permissions =
            [
                new()
                {
                    Name = "permission"
                }
            ]
        };

        factory.SessionQuery.Setup(m => m.SearchAsync(It.IsAny<Session.Specification>(), It.IsAny<CancellationToken>())).Returns(Task.FromResult(new List<Session> { session }.AsEnumerable()));

        var client = factory.GetAccessClient();

        var response = await client.Sessions.PostSearchAsync(new());

        Assert.That(response, Is.Not.Null);
        Assert.That(response.IsSuccessStatusCode, Is.True);
        Assert.That(response.Content, Is.Not.Null);
        Assert.That(response.Content!.First().IdentityId, Is.EqualTo(session.IdentityId));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Should_only_search_sessions_of_the_active_tenant_outside_the_system_tenant_async(bool isSystemTenant)
    {
        var otherTenantId = Guid.NewGuid();
        var tenantId = isSystemTenant ? new AccessOptions().SystemTenantId : Guid.NewGuid();
        var specifications = new List<Session.Specification>();
        var factory = new FixtureWebApplicationFactory(tenantId: tenantId);

        factory.SessionQuery.Setup(m => m.SearchAsync(Capture.In(specifications), It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new()
            {
                Id = Guid.NewGuid(),
                IdentityName = "identity",
                Permissions = [new() { Name = "permission", TenantId = tenantId }, new() { Name = "other-permission", TenantId = otherTenantId }]
            }
        ]);

        var response = await factory.GetAccessClient().Sessions.PostSearchAsync(new() { IdentityNameMatch = "identity" });

        Assert.That(response.IsSuccessStatusCode, Is.True);

        var specification = specifications.Single(item => item.IdentityNameMatch == "identity");

        Assert.That(specification.TenantId, Is.EqualTo(isSystemTenant ? null : (Guid?)tenantId));
        Assert.That(response.Content!.Single().Permissions.Select(item => item.TenantId), Is.EquivalentTo(isSystemTenant ? new[] { tenantId, otherTenantId } : [tenantId]));
    }

    [Test]
    public async Task Should_be_able_to_register_a_session_async()
    {
        var identityId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var factory = new FixtureWebApplicationFactory();
        var sessionToken = Guid.NewGuid();

        var session = new Session
        {
            Id = Guid.NewGuid(),
            IdentityId = identityId,
            DateRegistered = DateTimeOffset.Now,
            ExpiryDate = DateTimeOffset.Now.AddMinutes(5),
            Tokens =
            [
                new()
                {
                    TokenHash = Convert.ToHexString(sessionToken.ToByteArray())
                }
            ]
        };

        factory.Mediator.Setup(m => m.SendAsync<MediatorMiddleware>(It.IsAny<SessionRequest>(), It.IsAny<CancellationToken>()))
            .Callback<object, CancellationToken>((message, _) =>
            {
                var sessionRequest = (SessionRequest)message;

                sessionRequest.WithIdentity(new()
                {
                    Id = identityId,
                    Name = "identity-name",
                    Tenants =
                    [
                        new()
                        {
                            Id = tenantId,
                            Name = "System",
                            Status = TenantStatus.Active
                        }
                    ]
                }, tenantId);

                sessionRequest.Registered(sessionToken, session);
            });

        var client = factory.GetAccessClient();

        var sessionResponse = await client.Sessions.PostAsync(
            new Access.WebApi.Contracts.v1.SessionRequest
            {
                IdentityName = "identity-name",
                Password = "password"
            });

        Assert.That(sessionResponse, Is.Not.Null);
        Assert.That(sessionResponse.IsSuccessStatusCode, Is.True);
        Assert.That(sessionResponse.Content, Is.Not.Null);
        Assert.That(sessionResponse.Content!.Token, Is.EqualTo(sessionToken));
        Assert.That(sessionResponse.Content.Session!.IdentityName, Is.EqualTo(session.IdentityName));

        factory.Mediator.Verify(m => m.SendAsync<MediatorMiddleware>(It.IsAny<SessionRequest>(), It.IsAny<CancellationToken>()), Times.Once);
    }
}