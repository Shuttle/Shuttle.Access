using NUnit.Framework;
using Shuttle.Access.Application;
using Shuttle.Access.Events.Tenant.v1;

namespace Shuttle.Access.Tests.Participants;

[TestFixture]
public class SetTenantStatusParticipantFixture
{
    [Test]
    public async Task Should_be_able_to_disable_a_registered_tenant_async()
    {
        var eventStore = new FixtureEventStore();
        var id = Guid.NewGuid();
        var stream = await eventStore.GetAsync(id);

        stream.Add(new Tenant().Register("tenant", (int)TenantStatus.Active));

        await eventStore.SaveAsync(stream);

        await new SetTenantStatusParticipant(eventStore).HandleAsync(new(id, TenantStatus.Disabled, Guid.NewGuid(), "system"));

        Assert.That(eventStore.FindEvent<StatusSet>(id)?.Status, Is.EqualTo(TenantStatus.Disabled));
    }

    [TestCase(0)]
    [TestCase(3)]
    public void Should_not_be_able_to_use_an_undefined_status(int status)
    {
        Assert.That(() => new SetTenantStatus(Guid.NewGuid(), (TenantStatus)status, Guid.NewGuid(), "system"), Throws.TypeOf<InvalidOperationException>());
    }
}
