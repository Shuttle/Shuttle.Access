using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shuttle.Access.SqlServer;

namespace Shuttle.Access.Tests;

[TestFixture]
public class IdentityQueryFixture
{
    [Test]
    public async Task Should_only_return_identities_and_roles_of_the_tenant_async()
    {
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        var roleId = Guid.NewGuid();
        var otherRoleId = Guid.NewGuid();

        await using var dbContext = new AccessDbContext(new DbContextOptionsBuilder<AccessDbContext>().UseInMemoryDatabase($"{Guid.NewGuid()}").Options);

        dbContext.Tenants.AddRange(new SqlServer.Models.Tenant { Id = tenantId, Name = "tenant" }, new SqlServer.Models.Tenant { Id = otherTenantId, Name = "other-tenant" });
        dbContext.Identities.AddRange(new SqlServer.Models.Identity { Id = memberId, Name = "member" }, new SqlServer.Models.Identity { Id = otherId, Name = "other" });
        dbContext.Roles.AddRange(new SqlServer.Models.Role { Id = roleId, Name = "role", TenantId = tenantId }, new SqlServer.Models.Role { Id = otherRoleId, Name = "other-role", TenantId = otherTenantId });
        dbContext.IdentityTenants.AddRange(
            new SqlServer.Models.IdentityTenant { IdentityId = memberId, TenantId = tenantId },
            new SqlServer.Models.IdentityTenant { IdentityId = memberId, TenantId = otherTenantId },
            new SqlServer.Models.IdentityTenant { IdentityId = otherId, TenantId = otherTenantId });
        dbContext.IdentityRoles.AddRange(
            new SqlServer.Models.IdentityRole { IdentityId = memberId, RoleId = roleId, TenantId = tenantId },
            new SqlServer.Models.IdentityRole { IdentityId = memberId, RoleId = otherRoleId, TenantId = otherTenantId });

        await dbContext.SaveChangesAsync();

        // the same includes as those used to return an identity
        var identities = (await new IdentityQuery(dbContext).SearchAsync(new Query.Identity.Specification().IncludeAlternateNames().IncludeExternalLogins().IncludeTenants().IncludeRoles().IncludePermissions().WithTenantId(tenantId))).ToList();

        Assert.That(identities.Select(item => item.Id), Is.EqualTo(new[] { memberId }));
        Assert.That(identities[0].Roles.Select(item => item.Id), Is.EqualTo(new[] { roleId }));
    }
}
