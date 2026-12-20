using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using Shuttle.Access.SqlServer;

namespace Shuttle.Access.Tests;

[TestFixture]
public class AccessDbContextModelFixture
{
    [Test]
    public void Should_have_no_model_changes_pending_against_the_migration_snapshot()
    {
        // no connection is opened: the model is only compared with the snapshot in the migrations assembly
        var options = new DbContextOptionsBuilder<AccessDbContext>()
            .UseSqlServer("Data Source=.;Initial Catalog=Access;Integrated Security=True;TrustServerCertificate=True")
            .Options;

        using var dbContext = new AccessDbContext(options);

        Assert.That(dbContext.Database.HasPendingModelChanges(), Is.False);
    }
}
