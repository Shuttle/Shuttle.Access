using System.Net;
using Moq;
using NUnit.Framework;
using Shuttle.Access.Messages.v1;

namespace Shuttle.Access.Tests.Integration.WebApi.v1;

public class TenantsFixture
{
    [Test]
    public async Task Should_be_able_to_register_tenant_in_the_system_tenant_async()
    {
        var factory = new FixtureWebApplicationFactory();

        factory.IdentityQuery.Setup(m => m.CountAsync(It.IsAny<Query.Identity.Specification>(), It.IsAny<CancellationToken>())).Returns(ValueTask.FromResult(1));

        var response = await factory.GetAccessClient().Tenants.RegisterAsync(new()
        {
            Name = "tenant",
            AdministratorIdentityName = "identity-name"
        });

        Assert.That(response, Is.Not.Null);
        Assert.That(response.IsSuccessStatusCode, Is.True);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));

        factory.Bus.Verify(m => m.SendAsync(It.IsAny<RegisterTenant>(), null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Should_only_read_the_active_tenant_outside_the_system_tenant_async(bool isSystemTenant)
    {
        var otherTenantId = Guid.NewGuid();
        var tenantId = isSystemTenant ? new AccessOptions().SystemTenantId : Guid.NewGuid();
        var factory = new FixtureWebApplicationFactory(tenantId: tenantId);

        factory.TenantQuery.Setup(m => m.SearchAsync(It.IsAny<Query.Tenant.Specification>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Query.Tenant.Specification specification, CancellationToken _) => new[] { tenantId, otherTenantId }
                .Where(id => !specification.HasIds || specification.Ids.Contains(id))
                .Select(id => new Query.Tenant { Id = id, Name = $"{id}", Status = TenantStatus.Active })
                .ToList());

        var client = factory.GetAccessClient();

        var tenants = await client.Tenants.SearchAsync(new());

        Assert.That(tenants.Content!.Select(item => item.Id), Is.EquivalentTo(isSystemTenant ? new[] { tenantId, otherTenantId } : [tenantId]));

        Assert.That((await client.Tenants.GetAsync(tenantId)).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That((await client.Tenants.GetAsync(otherTenantId)).StatusCode, Is.EqualTo(isSystemTenant ? HttpStatusCode.OK : HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Should_not_be_able_to_register_tenant_outside_the_system_tenant_async()
    {
        var factory = new FixtureWebApplicationFactory(tenantId: Guid.NewGuid());

        var response = await factory.GetAccessClient().Tenants.RegisterAsync(new()
        {
            Name = "tenant",
            AdministratorIdentityName = "identity-name"
        });

        Assert.That(response, Is.Not.Null);
        Assert.That(response.IsSuccessStatusCode, Is.False);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        factory.Bus.Verify(m => m.SendAsync(It.IsAny<object>(), null), Times.Never);
    }

    [Test]
    public async Task Should_not_be_able_to_delete_tenant_outside_the_system_tenant_async()
    {
        var factory = new FixtureWebApplicationFactory(tenantId: Guid.NewGuid());

        var response = await factory.GetAccessClient().Tenants.DeleteAsync(Guid.NewGuid());

        Assert.That(response, Is.Not.Null);
        Assert.That(response.IsSuccessStatusCode, Is.False);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        factory.Bus.Verify(m => m.SendAsync(It.IsAny<object>(), null), Times.Never);
    }

    [TestCase(1, true)]
    [TestCase(2, true)]
    [TestCase(0, false)]
    [TestCase(3, false)]
    public async Task Should_only_be_able_to_set_a_defined_tenant_status_async(int status, bool isDefined)
    {
        var factory = new FixtureWebApplicationFactory();

        var response = await factory.GetAccessClient().Tenants.SetStatusAsync(Guid.NewGuid(), new()
        {
            Status = status
        });

        Assert.That(response.StatusCode, Is.EqualTo(isDefined ? HttpStatusCode.Accepted : HttpStatusCode.BadRequest));

        factory.Bus.Verify(m => m.SendAsync(It.Is<SetTenantStatus>(message => message.Status == status), null, It.IsAny<CancellationToken>()), isDefined ? Times.Once : Times.Never);
    }

    [Test]
    public async Task Should_not_be_able_to_register_tenant_with_an_undefined_status_async()
    {
        var factory = new FixtureWebApplicationFactory();

        factory.IdentityQuery.Setup(m => m.CountAsync(It.IsAny<Query.Identity.Specification>(), It.IsAny<CancellationToken>())).Returns(ValueTask.FromResult(1));

        var response = await factory.GetAccessClient().Tenants.RegisterAsync(new()
        {
            Name = "tenant",
            AdministratorIdentityName = "identity-name",
            Status = 0
        });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        factory.Bus.Verify(m => m.SendAsync(It.IsAny<RegisterTenant>(), null, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Should_not_be_able_to_set_tenant_status_outside_the_system_tenant_async()
    {
        var factory = new FixtureWebApplicationFactory(tenantId: Guid.NewGuid());

        var response = await factory.GetAccessClient().Tenants.SetStatusAsync(Guid.NewGuid(), new()
        {
            Status = 1
        });

        Assert.That(response, Is.Not.Null);
        Assert.That(response.IsSuccessStatusCode, Is.False);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        factory.Bus.Verify(m => m.SendAsync(It.IsAny<object>(), null), Times.Never);
    }
}
