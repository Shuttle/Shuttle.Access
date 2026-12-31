using System.Net;
using Moq;
using NUnit.Framework;
using Shuttle.Access.Messages.v1;

namespace Shuttle.Access.Tests.Integration.WebApi.v1;

[TestFixture]
public class RolesFixture
{
    private static Query.Role CreateRole()
    {
        return new()
        {
            Id = Guid.NewGuid(),
            Name = "name",
            Permissions =
            [
                new()
                {
                    Id = Guid.NewGuid(),
                        Name = "system://permission-a",
                        Status = PermissionStatus.Active
                },
                new()
                {
                    Id = Guid.NewGuid(),
                        Name = "system://permission-b",
                        Status = PermissionStatus.Active
                }
            ]
        };
    }

    [Test]
    public async Task Should_be_able_to_search_roles_async()
    {
        var factory = new FixtureWebApplicationFactory();

        var role = CreateRole();

        factory.RoleQuery.Setup(m => m.SearchAsync(It.IsAny<Query.Role.Specification>(), It.IsAny<CancellationToken>())).Returns(
            Task.FromResult(new List<Query.Role>
            {
                role
            }.AsEnumerable()));

        var client = factory.GetAccessClient();

        var response = await client.Roles.SearchAsync(new());

        Assert.That(response, Is.Not.Null);
        Assert.That(response.IsSuccessStatusCode, Is.True);
        Assert.That(response.Content, Is.Not.Null);
        Assert.That(response.Content!.Count, Is.EqualTo(1));

        var responseRole = response.Content[0];

        Assert.That(responseRole.Id, Is.EqualTo(role.Id));
        Assert.That(responseRole.Name, Is.EqualTo(role.Name));
        Assert.That(responseRole.Permissions.Find(item => item.Id == role.Permissions.ElementAt(0).Id), Is.Not.Null);
        Assert.That(responseRole.Permissions.Find(item => item.Id == role.Permissions.ElementAt(1).Id), Is.Not.Null);
    }

    [Test]
    public async Task Should_be_able_to_get_role_by_id_async()
    {
        var factory = new FixtureWebApplicationFactory();

        var role = CreateRole();

        factory.RoleQuery.Setup(m => m.SearchAsync(It.IsAny<Query.Role.Specification>(), It.IsAny<CancellationToken>())).Returns(
            Task.FromResult(new List<Query.Role>
            {
                role
            }.AsEnumerable()));

        var client = factory.GetAccessClient();

        var response = await client.Roles.GetAsync(role.Id);

        Assert.That(response, Is.Not.Null);
        Assert.That(response.IsSuccessStatusCode, Is.True);
        Assert.That(response.Content, Is.Not.Null);
        Assert.That(response.Content!.Id, Is.EqualTo(role.Id));
        Assert.That(response.Content.Name, Is.EqualTo(role.Name));
        Assert.That(response.Content.Permissions.Find(item => item.Id == role.Permissions.ElementAt(0).Id), Is.Not.Null);
        Assert.That(response.Content.Permissions.Find(item => item.Id == role.Permissions.ElementAt(1).Id), Is.Not.Null);
    }

    [Test]
    public async Task Should_be_able_to_delete_role_async()
    {
        var id = Guid.NewGuid();

        var factory = new FixtureWebApplicationFactory();

        factory.Bus.Setup(m => m.SendAsync(It.Is<RemoveRole>(message => message.Id.Equals(id)), null, It.IsAny<CancellationToken>())).Verifiable();

        var response = await factory.GetAccessClient().Roles.DeleteAsync(id);

        Assert.That(response, Is.Not.Null);
        Assert.That(response.IsSuccessStatusCode, Is.True);

        factory.Bus.VerifyAll();
    }

    private static FixtureWebApplicationFactory CreateTenantFactory(Guid tenantId, IEnumerable<Query.Role> roles)
    {
        var factory = new FixtureWebApplicationFactory(tenantId: tenantId);

        factory.RoleQuery.Setup(m => m.SearchAsync(It.IsAny<Query.Role.Specification>(), It.IsAny<CancellationToken>())).ReturnsAsync(roles);
        factory.PermissionQuery.Setup(m => m.SearchAsync(It.IsAny<Query.Permission.Specification>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Query.Permission { Id = Guid.NewGuid() }]);

        return factory;
    }

    private static async Task<HttpStatusCode?[]> ChangeRoleAsync(FixtureWebApplicationFactory factory, Guid id)
    {
        var client = factory.GetAccessClient();

        return
        [
            (await factory.CreateClient().PatchAsJsonAsync($"/v1/roles/{id}/name", new { Name = "new-name" })).StatusCode,
            (await client.Roles.SetPermissionStatusAsync(id, Guid.NewGuid(), new() { Active = true })).StatusCode,
            (await client.Roles.DeleteAsync(id)).StatusCode
        ];
    }

    [Test]
    public async Task Should_be_able_to_change_role_of_the_same_tenant_outside_the_system_tenant_async()
    {
        var tenantId = Guid.NewGuid();
        var role = new Query.Role { Id = Guid.NewGuid(), TenantId = tenantId };
        var factory = CreateTenantFactory(tenantId, [role]);

        Assert.That(await ChangeRoleAsync(factory, role.Id), Is.All.EqualTo(HttpStatusCode.Accepted));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Should_not_be_able_to_change_role_of_another_tenant_or_unknown_role_outside_the_system_tenant_async(bool exists)
    {
        var role = new Query.Role { Id = Guid.NewGuid(), TenantId = Guid.NewGuid() };
        var factory = CreateTenantFactory(Guid.NewGuid(), exists ? [role] : []);

        Assert.That(await ChangeRoleAsync(factory, role.Id), Is.All.EqualTo(HttpStatusCode.Forbidden));
        Assert.That(factory.Bus.Invocations, Is.Empty);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Should_only_read_roles_of_the_active_tenant_outside_the_system_tenant_async(bool isSystemTenant)
    {
        var tenantId = isSystemTenant ? new AccessOptions().SystemTenantId : Guid.NewGuid();
        var specifications = new List<Query.Role.Specification>();
        var factory = new FixtureWebApplicationFactory(tenantId: tenantId);

        factory.RoleQuery.Setup(m => m.SearchAsync(Capture.In(specifications), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        factory.RoleQuery.Setup(m => m.PermissionsAsync(Capture.In(specifications), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var client = factory.GetAccessClient();

        await client.Roles.GetAsync(Guid.NewGuid());
        await client.Roles.PermissionAvailabilityAsync(Guid.NewGuid(), new() { Values = [Guid.NewGuid()] });
        await factory.CreateClient().PostAsJsonAsync("/v1/roles/download", new[] { Guid.NewGuid() });

        Assert.That(specifications, Has.Count.EqualTo(3));
        Assert.That(specifications.Select(item => item.TenantId), Is.All.EqualTo(isSystemTenant ? null : (Guid?)tenantId));
    }

    private static async Task<(HttpStatusCode, List<RegisterRole>, List<RegisterPermission>)> UploadAsync(Guid tenantId, string permissionName, bool isFile, int status = 1)
    {
        var factory = new FixtureWebApplicationFactory(tenantId: tenantId);
        var roles = new List<RegisterRole>();
        var permissions = new List<RegisterPermission>();

        factory.PermissionQuery.Setup(m => m.SearchAsync(It.IsAny<Query.Permission.Specification>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new() { Id = Guid.NewGuid(), Name = "system://known" }]);
        factory.Bus.Setup(m => m.SendAsync(Capture.In(roles), null, It.IsAny<CancellationToken>()));
        factory.Bus.Setup(m => m.SendAsync(Capture.In(permissions), null, It.IsAny<CancellationToken>()));

        var content = JsonContent.Create(new[]
        {
            new
            {
                Name = "role-a",
                TenantId = Guid.NewGuid(),
                Permissions = new[] { new { Name = "system://known", Status = 1 }, new { Name = permissionName, Status = status } }
            },
            new
            {
                Name = "role-b",
                TenantId = Guid.Empty,
                Permissions = new[] { new { Name = permissionName, Status = status } }
            }
        });

        var client = factory.CreateClient();

        var response = isFile
            ? await client.PostAsync("/v1/roles/file", new MultipartFormDataContent { { content, "file", "roles.json" } })
            : await client.PostAsync("/v1/roles/upload", content);

        return (response.StatusCode, roles, permissions);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Should_not_be_able_to_upload_roles_with_missing_permissions_that_have_an_undefined_status_async(bool isFile)
    {
        var (statusCode, roles, permissions) = await UploadAsync(new AccessOptions().SystemTenantId, "system://missing", isFile, 0);

        Assert.That(statusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(roles, Is.Empty);
        Assert.That(permissions, Is.Empty);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Should_be_able_to_upload_roles_with_missing_permissions_in_the_system_tenant_async(bool isFile)
    {
        var tenantId = new AccessOptions().SystemTenantId;

        var (statusCode, roles, permissions) = await UploadAsync(tenantId, "system://missing", isFile);

        Assert.That(statusCode, Is.EqualTo(HttpStatusCode.Accepted));
        Assert.That(permissions.Select(item => item.Name), Is.EqualTo(new[] { "system://missing" }));
        Assert.That(roles.Select(item => item.Name), Is.EqualTo(new[] { "role-a", "role-b" }));
        Assert.That(roles.Select(item => item.TenantId), Is.All.EqualTo(tenantId));
        Assert.That(roles.Select(item => item.AuditIdentityName), Is.All.EqualTo("identity-name"));
        Assert.That(roles[0].Permissions.Select(item => item.Name), Is.EqualTo(new[] { "system://known", "system://missing" }));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Should_be_able_to_upload_roles_with_known_permissions_to_the_active_tenant_async(bool isFile)
    {
        var tenantId = Guid.NewGuid();

        var (statusCode, roles, permissions) = await UploadAsync(tenantId, "system://known", isFile);

        Assert.That(statusCode, Is.EqualTo(HttpStatusCode.Accepted));
        Assert.That(permissions, Is.Empty);
        Assert.That(roles, Has.Count.EqualTo(2));
        Assert.That(roles.Select(item => item.TenantId), Is.All.EqualTo(tenantId));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Should_not_be_able_to_register_permissions_by_uploading_roles_outside_the_system_tenant_async(bool isFile)
    {
        var (statusCode, roles, permissions) = await UploadAsync(Guid.NewGuid(), "system://missing", isFile);

        Assert.That(statusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(permissions, Is.Empty);
        Assert.That(roles, Is.Empty);
    }

    [Test]
    public async Task Should_be_able_to_set_role_async()
    {
        var permissionId = Guid.NewGuid();

        var factory = new FixtureWebApplicationFactory();

        factory.PermissionQuery.Setup(m => m.SearchAsync(It.IsAny<Query.Permission.Specification>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Query.Permission { Id = permissionId }]);

        factory.Bus.Setup(m =>
                m.SendAsync(It.Is<SetRolePermissionStatus>(message => message.PermissionId.Equals(permissionId)), null, It.IsAny<CancellationToken>()))
            .Verifiable();

        var response = await factory.GetAccessClient().Roles.SetPermissionStatusAsync(Guid.NewGuid(), permissionId, new()
        {
            Active = true
        });

        Assert.That(response, Is.Not.Null);
        Assert.That(response.IsSuccessStatusCode, Is.True);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));

        factory.Bus.VerifyAll();
    }

    [Test]
    public async Task Should_not_be_able_to_add_unknown_permission_to_role_async()
    {
        var factory = new FixtureWebApplicationFactory();

        factory.PermissionQuery.Setup(m => m.SearchAsync(It.IsAny<Query.Permission.Specification>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var response = await factory.GetAccessClient().Roles.SetPermissionStatusAsync(Guid.NewGuid(), Guid.NewGuid(), new()
        {
            Active = true
        });

        Assert.That(response, Is.Not.Null);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        factory.Bus.Verify(m => m.SendAsync(It.IsAny<SetRolePermissionStatus>(), null, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Test]
    public async Task Should_be_able_to_get_role_async()
    {
        var activePermissionId = Guid.NewGuid();
        var inactivePermissionId = Guid.NewGuid();

        var factory = new FixtureWebApplicationFactory();

        factory.RoleQuery.Setup(m => m.PermissionsAsync(It.IsAny<Query.Role.Specification>(), It.IsAny<CancellationToken>())).Returns(
            Task.FromResult(new List<Query.Permission>
            {
                new()
                {
                    Id = activePermissionId,
                    Name = "system://permission-a"
                }
            }.AsEnumerable()));

        var response = await factory.GetAccessClient().Roles.PermissionAvailabilityAsync(Guid.NewGuid(), new()
        {
            Values =
            [
                activePermissionId,
                inactivePermissionId
            ]
        });

        Assert.That(response, Is.Not.Null);
        Assert.That(response.IsSuccessStatusCode, Is.True);
        Assert.That(response.Content, Is.Not.Null);

        Assert.That(response.Content!.Count, Is.EqualTo(2));

        var permission = response.Content.Find(item => item.Id == activePermissionId);

        Assert.That(permission, Is.Not.Null);
        Assert.That(permission!.Active, Is.True);

        permission = response.Content.Find(item => item.Id == inactivePermissionId);

        Assert.That(permission, Is.Not.Null);
        Assert.That(permission!.Active, Is.False);
    }

    [Test]
    public async Task Should_be_able_to_register_role_async()
    {
        var accessOptions = new AccessOptions();
        var factory = new FixtureWebApplicationFactory();

        var response = await factory.GetAccessClient().Roles.RegisterAsync(new()
        {
            TenantId = accessOptions.SystemTenantId,
            Name = "role"
        });

        Assert.That(response, Is.Not.Null);
        Assert.That(response.IsSuccessStatusCode, Is.True);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));

        factory.Bus.Verify(m => m.SendAsync(It.IsAny<RegisterRole>(), null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Should_be_able_to_register_role_for_another_tenant_from_the_system_tenant_async()
    {
        var tenantId = Guid.NewGuid();
        var factory = new FixtureWebApplicationFactory();

        var response = await factory.GetAccessClient().Roles.RegisterAsync(new()
        {
            TenantId = tenantId,
            Name = "role"
        });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));

        factory.Bus.Verify(m => m.SendAsync(It.Is<RegisterRole>(message => message.TenantId.Equals(tenantId)), null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Should_not_be_able_to_register_role_for_another_tenant_from_a_non_system_tenant_async()
    {
        var factory = new FixtureWebApplicationFactory(tenantId: Guid.NewGuid());

        var response = await factory.GetAccessClient().Roles.RegisterAsync(new()
        {
            TenantId = Guid.NewGuid(),
            Name = "role"
        });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        factory.Bus.Verify(m => m.SendAsync(It.IsAny<RegisterRole>(), null, It.IsAny<CancellationToken>()), Times.Never);
    }

    [TestCase(AccessPermissions.Roles.Register, true, true, HttpStatusCode.Accepted)]
    [TestCase(AccessPermissions.Roles.Register, true, false, HttpStatusCode.Accepted)]
    [TestCase(AccessPermissions.Roles.Register, false, true, HttpStatusCode.Forbidden)]
    [TestCase(AccessPermissions.Roles.Register, false, false, HttpStatusCode.Forbidden)]
    [TestCase(AccessPermissions.Roles.Manage, true, false, HttpStatusCode.Accepted)]
    [TestCase(AccessPermissions.Roles.Manage, false, true, HttpStatusCode.Forbidden)]
    [TestCase(AccessPermissions.Roles.View, true, false, HttpStatusCode.Forbidden)]
    [TestCase(AccessPermissions.Tenants.Manage, true, false, HttpStatusCode.Accepted)]
    [TestCase(AccessPermissions.Tenants.Manage, false, true, HttpStatusCode.Accepted)]
    [TestCase(AccessPermissions.Tenants.Manage, false, false, HttpStatusCode.Forbidden)]
    public async Task Should_require_permission_to_register_role_async(string permission, bool isActiveTenant, bool isSystemTenant, HttpStatusCode expected)
    {
        var activeTenantId = isSystemTenant ? new AccessOptions().SystemTenantId : Guid.NewGuid();
        var tenantId = isActiveTenant ? activeTenantId : Guid.NewGuid();
        var factory = new FixtureWebApplicationFactory(tenantId: activeTenantId, permission: permission);

        var response = await factory.GetAccessClient().Roles.RegisterAsync(new()
        {
            TenantId = tenantId,
            Name = "role"
        });

        Assert.That(response.StatusCode, Is.EqualTo(expected));

        factory.Bus.Verify(m => m.SendAsync(It.Is<RegisterRole>(message => message.TenantId.Equals(tenantId)), null, It.IsAny<CancellationToken>()), Times.Exactly(expected == HttpStatusCode.Accepted ? 1 : 0));
    }

    [Test]
    public async Task Should_be_able_to_register_role_in_the_active_tenant_when_no_tenant_is_specified_async()
    {
        var tenantId = Guid.NewGuid();
        var factory = new FixtureWebApplicationFactory(tenantId: tenantId, permission: AccessPermissions.Roles.Register);

        var response = await factory.GetAccessClient().Roles.RegisterAsync(new() { Name = "role" });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));

        factory.Bus.Verify(m => m.SendAsync(It.Is<RegisterRole>(message => message.TenantId.Equals(tenantId)), null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Should_not_be_able_to_register_role_for_unknown_tenant_async()
    {
        var factory = new FixtureWebApplicationFactory();

        factory.TenantQuery.Setup(m => m.CountAsync(It.IsAny<Query.Tenant.Specification>(), It.IsAny<CancellationToken>())).ReturnsAsync(0);

        var response = await factory.GetAccessClient().Roles.RegisterAsync(new()
        {
            TenantId = Guid.NewGuid(),
            Name = "role"
        });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        factory.Bus.Verify(m => m.SendAsync(It.IsAny<RegisterRole>(), null, It.IsAny<CancellationToken>()), Times.Never);
    }
}