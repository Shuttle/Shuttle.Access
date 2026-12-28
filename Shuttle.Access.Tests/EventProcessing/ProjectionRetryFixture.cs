using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NUnit.Framework;
using Shuttle.Access.EventProcessing.v1.EventHandlers;
using Shuttle.Access.Messages.v1;
using Shuttle.Access.Query;
using Shuttle.Access.SqlServer;
using Shuttle.Hopper;
using Shuttle.Recall;
using ExtensionsOptions = Microsoft.Extensions.Options.Options;

namespace Shuttle.Access.Tests.EventProcessing;

/// <summary>
///     The row is saved before the message is published.  When the publishing fails, the event is handled again: the row may
///     not be added a second time, and the message still has to be published.
/// </summary>
[TestFixture]
public class ProjectionRetryFixture
{
    private readonly Guid _id = Guid.NewGuid();
    private readonly Guid _permissionId = Guid.NewGuid();
    private readonly Guid _roleId = Guid.NewGuid();
    private readonly Guid _tenantId = Guid.NewGuid();

    private Mock<IBus> _bus = null!;
    private DbContextOptions<AccessDbContext> _dbContextOptions = null!;

    [SetUp]
    public async Task SetUp()
    {
        _dbContextOptions = new DbContextOptionsBuilder<AccessDbContext>().UseInMemoryDatabase($"{Guid.NewGuid()}").Options;
        _bus = new();

        await using var dbContext = new AccessDbContext(_dbContextOptions);

        dbContext.Tenants.Add(new() { Id = _tenantId, Name = "tenant", Status = 1 });
        dbContext.Permissions.Add(new() { Id = _permissionId, Name = "sample://permission", Description = string.Empty, Status = 1 });
        dbContext.Roles.Add(new() { Id = _roleId, Name = "role", TenantId = _tenantId });

        await dbContext.SaveChangesAsync();
    }

    [Test]
    public async Task Should_be_able_to_retry_a_registered_permission_async()
    {
        await RetryAsync<Events.Permission.v1.Registered, PermissionRegistered>(GetPermissionHandler, new() { Name = "sample://other", Status = PermissionStatus.Active },
            dbContext => dbContext.Permissions.CountAsync(item => item.Id == _id), message => message.Id == _id && message.Name == "sample://other");
    }

    [Test]
    public async Task Should_be_able_to_retry_a_registered_role_async()
    {
        await RetryAsync<Events.Role.v1.Registered, RoleRegistered>(GetRoleHandler, new() { Name = "other" },
            dbContext => dbContext.Roles.CountAsync(item => item.Id == _id && item.TenantId == _tenantId), message => message.Id == _id && message.Name == "other");
    }

    [Test]
    public async Task Should_be_able_to_retry_a_registered_role_of_a_tenant_async()
    {
        await RetryAsync<Events.Role.v2.Registered, Messages.v2.RoleRegistered>(GetRoleHandler, new() { Name = "other", TenantId = _tenantId },
            dbContext => dbContext.Roles.CountAsync(item => item.Id == _id), message => message.Id == _id && message.TenantId == _tenantId);
    }

    [Test]
    public async Task Should_be_able_to_retry_an_added_role_permission_async()
    {
        await RetryAsync<Events.Role.v1.PermissionAdded, RolePermissionAdded>(GetRoleHandler, new() { PermissionId = _permissionId },
            dbContext => dbContext.RolePermissions.CountAsync(item => item.RoleId == _roleId && item.PermissionId == _permissionId), message => message.RoleId == _roleId && message.PermissionId == _permissionId, _roleId);
    }

    [Test]
    public async Task Should_be_able_to_retry_a_registered_identity_async()
    {
        await RetryAsync<Events.Identity.v1.Registered, IdentityRegistered>(GetIdentityHandler, new() { Name = "identity", RegisteredBy = "fixture", Activated = true },
            dbContext => dbContext.Identities.CountAsync(item => item.Id == _id), message => message.Id == _id && message.Name == "identity" && message.Activated);
    }

    [Test]
    public async Task Should_be_able_to_retry_an_added_alternate_name_async()
    {
        await AddIdentityAsync();

        await RetryAsync<Events.Identity.v1.AlternateNameAdded, IdentityAlternateNameAdded>(GetIdentityHandler, new() { Name = "alternate" },
            dbContext => dbContext.IdentityAlternateNames.CountAsync(item => item.IdentityId == _id && item.Name == "alternate"), message => message.Id == _id && message.Name == "alternate");
    }

    [Test]
    public async Task Should_be_able_to_retry_an_added_identity_role_async()
    {
        await AddIdentityAsync();

        await RetryAsync<Events.Identity.v1.RoleAdded, IdentityRoleAdded>(GetIdentityHandler, new() { RoleId = _roleId },
            dbContext => dbContext.IdentityRoles.CountAsync(item => item.IdentityId == _id && item.RoleId == _roleId), message => message.IdentityId == _id && message.RoleId == _roleId);

        await using var context = new AccessDbContext(_dbContextOptions);

        Assert.That(await context.IdentityTenants.CountAsync(item => item.IdentityId == _id && item.TenantId == _tenantId), Is.EqualTo(1));
    }

    [Test]
    public async Task Should_be_able_to_retry_an_added_identity_tenant_async()
    {
        await AddIdentityAsync();

        await RetryAsync<Events.Identity.v1.TenantAdded, IdentityTenantAdded>(GetIdentityHandler, new() { TenantId = _tenantId },
            dbContext => dbContext.IdentityTenants.CountAsync(item => item.IdentityId == _id && item.TenantId == _tenantId), message => message.IdentityId == _id && message.TenantId == _tenantId);
    }

    [Test]
    public async Task Should_be_able_to_retry_a_registered_tenant_async()
    {
        await RetryAsync<Events.Tenant.v1.Registered, TenantRegistered>(dbContext => new TenantHandler(NullLogger<TenantHandler>.Instance, dbContext, _bus.Object), new() { Name = "other", Status = 1 },
            dbContext => dbContext.Tenants.CountAsync(item => item.Id == _id), message => message.Id == _id && message.Name == "other");
    }

    [Test]
    public async Task Should_be_able_to_retry_a_registered_client_async()
    {
        await RetryAsync<Events.Client.v1.Registered, ClientRegistered>(dbContext => new ClientHandler(NullLogger<ClientHandler>.Instance, dbContext, _bus.Object), new() { ClientId = "client", DisplayName = "Client" },
            dbContext => dbContext.Clients.CountAsync(item => item.Id == _id), message => message.Id == _id && message.ClientId == "client");
    }

    private async Task AddIdentityAsync()
    {
        await using var dbContext = new AccessDbContext(_dbContextOptions);

        dbContext.Identities.Add(new() { Id = _id, Name = "identity", Description = string.Empty, RegisteredBy = "fixture" });

        await dbContext.SaveChangesAsync();
    }

    private IdentityHandler GetIdentityHandler(AccessDbContext dbContext)
    {
        return new(NullLogger<IdentityHandler>.Instance, dbContext, new RoleQuery(dbContext), new TenantQuery(dbContext), new Mock<ISessionQuery>().Object, _bus.Object);
    }

    private PermissionHandler GetPermissionHandler(AccessDbContext dbContext)
    {
        return new(NullLogger<PermissionHandler>.Instance, dbContext, _bus.Object);
    }

    private RoleHandler GetRoleHandler(AccessDbContext dbContext)
    {
        return new(NullLogger<RoleHandler>.Instance, ExtensionsOptions.Create(new AccessOptions { SystemTenantId = _tenantId }), dbContext, new PermissionQuery(dbContext), _bus.Object);
    }

    private async Task RetryAsync<TEvent, TMessage>(Func<AccessDbContext, IEventHandler<TEvent>> getHandler, TEvent @event, Func<AccessDbContext, Task<int>> count, Func<TMessage, bool> isExpected, Guid? id = null)
        where TEvent : class
        where TMessage : class
    {
        var published = new List<TMessage>();
        var attempts = 0;

        _bus.Setup(m => m.PublishAsync(It.IsAny<TMessage>(), It.IsAny<Action<TransportMessageBuilder>?>(), It.IsAny<CancellationToken>()))
            .Returns((object message, Action<TransportMessageBuilder>? _, CancellationToken _) =>
            {
                if (++attempts == 1)
                {
                    throw new InvalidOperationException("The message could not be published.");
                }

                published.Add((TMessage)message);

                return Task.FromResult<IEnumerable<TransportMessage>>([]);
            });

        var context = new Mock<IEventHandlerContext<TEvent>>();

        context.Setup(m => m.PrimitiveEvent).Returns(new PrimitiveEvent(id ?? _id, Guid.NewGuid(), 1, typeof(TEvent).FullName!, [], DateTimeOffset.UtcNow, null, null));
        context.Setup(m => m.Event).Returns(@event);

        // every attempt has its own context, as in the event processing
        await using (var dbContext = new AccessDbContext(_dbContextOptions))
        {
            var handler = getHandler(dbContext);

            Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(context.Object));
        }

        await using (var dbContext = new AccessDbContext(_dbContextOptions))
        {
            Assert.That(await count(dbContext), Is.EqualTo(1), "The row should have been saved before the message is published.");
        }

        await using (var dbContext = new AccessDbContext(_dbContextOptions))
        {
            await getHandler(dbContext).HandleAsync(context.Object);
        }

        await using (var dbContext = new AccessDbContext(_dbContextOptions))
        {
            Assert.That(await count(dbContext), Is.EqualTo(1));
        }

        Assert.That(published, Has.Count.EqualTo(1));
        Assert.That(isExpected(published[0]), Is.True);
    }
}
