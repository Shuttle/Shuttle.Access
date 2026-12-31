using Microsoft.EntityFrameworkCore;
using Moq;
using NUnit.Framework;
using Shuttle.Access.SqlServer;

namespace Shuttle.Access.Tests;

[TestFixture]
public class SessionQueryFixture
{
    [Test]
    public async Task Should_only_return_sessions_of_identities_in_the_tenant_async()
    {
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var otherId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();

        await using var dbContext = new AccessDbContext(new DbContextOptionsBuilder<AccessDbContext>().UseInMemoryDatabase($"{Guid.NewGuid()}").Options);

        dbContext.Tenants.AddRange(new SqlServer.Models.Tenant { Id = tenantId, Name = "tenant" }, new SqlServer.Models.Tenant { Id = otherTenantId, Name = "other-tenant" });
        dbContext.Identities.AddRange(new SqlServer.Models.Identity { Id = memberId, Name = "member" }, new SqlServer.Models.Identity { Id = otherId, Name = "other" });
        dbContext.IdentityTenants.AddRange(
            new SqlServer.Models.IdentityTenant { IdentityId = memberId, TenantId = tenantId },
            new SqlServer.Models.IdentityTenant { IdentityId = memberId, TenantId = otherTenantId },
            new SqlServer.Models.IdentityTenant { IdentityId = otherId, TenantId = otherTenantId });
        dbContext.Sessions.AddRange(new SqlServer.Models.Session { Id = sessionId, IdentityId = memberId }, new SqlServer.Models.Session { Id = Guid.NewGuid(), IdentityId = otherId });

        await dbContext.SaveChangesAsync();

        var query = new SessionQuery(dbContext, Mock.Of<IHashingService>());

        Assert.That((await query.SearchAsync(new Query.Session.Specification().WithTenantId(tenantId))).Select(item => item.Id), Is.EqualTo(new[] { sessionId }));
        Assert.That((await query.SearchAsync(new())).Count(), Is.EqualTo(2));
    }

    [Test]
    public void Should_regard_the_tenant_as_criteria()
    {
        // `RemoveAsync` removes every session when there are no criteria
        Assert.That(new Query.Session.Specification().WithTenantId(Guid.NewGuid()).HasCriteria, Is.True);
    }
}
