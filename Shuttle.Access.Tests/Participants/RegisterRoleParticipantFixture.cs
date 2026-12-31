using Microsoft.Extensions.Options;
using Moq;
using NUnit.Framework;
using Shuttle.Access.Application;
using Shuttle.Access.Events.Role.v2;
using Shuttle.Recall.SqlServer.Storage;

namespace Shuttle.Access.Tests.Participants;

[TestFixture]
public class RegisterRoleParticipantFixture
{
    [Test]
    public async Task Should_be_able_to_add_role_async()
    {
        var eventStore = new FixtureEventStore();
        var idKeyRepository = new Mock<IIdKeyRepository>();

        idKeyRepository.Setup(m => m.ContainsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(await ValueTask.FromResult(false));

        var tenantQuery = new Mock<ITenantQuery>();

        tenantQuery.Setup(m => m.CountAsync(It.IsAny<Query.Tenant.Specification>(), It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var participant = new RegisterRoleParticipant(Options.Create(new AccessOptions()), eventStore, idKeyRepository.Object, new Mock<IPermissionQuery>().Object, tenantQuery.Object);

        var tenantId = Guid.NewGuid();
        var registerRole = new RegisterRole(Guid.NewGuid(), tenantId, "role-name", tenantId, "test");

        await participant.HandleAsync(registerRole, CancellationToken.None);

        var @event = eventStore.FindEvent<Registered>(registerRole.Id);

        Assert.That(@event, Is.Not.Null);

        Assert.That(registerRole.Name, Is.EqualTo(registerRole.Name));
    }

    [Test]
    public async Task Should_not_be_able_to_change_role_of_another_tenant_by_registering_it_async()
    {
        var eventStore = new FixtureEventStore();
        var idKeyRepository = new Mock<IIdKeyRepository>();
        var tenantQuery = new Mock<ITenantQuery>();
        var permissionQuery = new Mock<IPermissionQuery>();
        var permissionId = Guid.NewGuid();

        tenantQuery.Setup(m => m.CountAsync(It.IsAny<Query.Tenant.Specification>(), It.IsAny<CancellationToken>())).ReturnsAsync(1);
        permissionQuery.Setup(m => m.SearchAsync(It.IsAny<Query.Permission.Specification>(), It.IsAny<CancellationToken>())).ReturnsAsync([new Query.Permission { Id = permissionId }]);

        var participant = new RegisterRoleParticipant(Options.Create(new AccessOptions()), eventStore, idKeyRepository.Object, permissionQuery.Object, tenantQuery.Object);

        var id = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();

        await participant.HandleAsync(new(id, tenantId, "role-name", tenantId, "test"), CancellationToken.None);

        idKeyRepository.Invocations.Clear();

        var exception = await Assert.ThrowsAsync<ApplicationException>(async () => await participant.HandleAsync(new RegisterRole(id, otherTenantId, "role-name", otherTenantId, "test").AddPermissionId(permissionId), CancellationToken.None));

        Assert.That(exception!.Message, Does.Contain("does not belong to the tenant"));
        Assert.That(eventStore.FindEvent<Events.Role.v1.PermissionAdded>(id), Is.Null);

        idKeyRepository.Verify(m => m.AddAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Should_regard_role_registered_without_a_tenant_as_that_of_the_system_tenant_async()
    {
        var eventStore = new FixtureEventStore();
        var tenantQuery = new Mock<ITenantQuery>();
        var permissionQuery = new Mock<IPermissionQuery>();
        var permissionId = Guid.NewGuid();
        var systemTenantId = new AccessOptions().SystemTenantId;

        tenantQuery.Setup(m => m.CountAsync(It.IsAny<Query.Tenant.Specification>(), It.IsAny<CancellationToken>())).ReturnsAsync(1);
        permissionQuery.Setup(m => m.SearchAsync(It.IsAny<Query.Permission.Specification>(), It.IsAny<CancellationToken>())).ReturnsAsync([new Query.Permission { Id = permissionId }]);

        var id = Guid.NewGuid();

        eventStore.Get(id).Add(new Events.Role.v1.Registered { Name = "role-name" });

        await new RegisterRoleParticipant(Options.Create(new AccessOptions()), eventStore, new Mock<IIdKeyRepository>().Object, permissionQuery.Object, tenantQuery.Object)
            .HandleAsync(new RegisterRole(id, systemTenantId, "role-name", systemTenantId, "test").AddPermissionId(permissionId), CancellationToken.None);

        Assert.That(eventStore.FindEvent<Events.Role.v1.PermissionAdded>(id), Is.Not.Null);
    }

    [Test]
    public void Should_not_be_able_to_add_role_for_unknown_tenant()
    {
        var eventStore = new FixtureEventStore();
        var idKeyRepository = new Mock<IIdKeyRepository>();
        var tenantQuery = new Mock<ITenantQuery>();

        tenantQuery.Setup(m => m.CountAsync(It.IsAny<Query.Tenant.Specification>(), It.IsAny<CancellationToken>())).ReturnsAsync(0);

        var participant = new RegisterRoleParticipant(Options.Create(new AccessOptions()), eventStore, idKeyRepository.Object, new Mock<IPermissionQuery>().Object, tenantQuery.Object);

        var tenantId = Guid.NewGuid();
        var registerRole = new RegisterRole(Guid.NewGuid(), tenantId, "role-name", tenantId, "test");

        Assert.ThrowsAsync<ApplicationException>(async () => await participant.HandleAsync(registerRole, CancellationToken.None));

        Assert.That(eventStore.FindEvent<Registered>(registerRole.Id), Is.Null);

        idKeyRepository.Verify(m => m.AddAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public void Should_not_be_able_to_add_role_with_unknown_permission_id()
    {
        var eventStore = new FixtureEventStore();
        var idKeyRepository = new Mock<IIdKeyRepository>();
        var tenantQuery = new Mock<ITenantQuery>();
        var permissionQuery = new Mock<IPermissionQuery>();

        tenantQuery.Setup(m => m.CountAsync(It.IsAny<Query.Tenant.Specification>(), It.IsAny<CancellationToken>())).ReturnsAsync(1);
        permissionQuery.Setup(m => m.SearchAsync(It.IsAny<Query.Permission.Specification>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var participant = new RegisterRoleParticipant(Options.Create(new AccessOptions()), eventStore, idKeyRepository.Object, permissionQuery.Object, tenantQuery.Object);

        var tenantId = Guid.NewGuid();
        var registerRole = new RegisterRole(Guid.NewGuid(), tenantId, "role-name", tenantId, "test").AddPermissionId(Guid.NewGuid());

        Assert.ThrowsAsync<ApplicationException>(async () => await participant.HandleAsync(registerRole, CancellationToken.None));

        Assert.That(eventStore.FindEvent<Registered>(registerRole.Id), Is.Null);

        idKeyRepository.Verify(m => m.AddAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}