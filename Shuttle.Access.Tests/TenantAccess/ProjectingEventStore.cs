using Moq;
using Shuttle.Access.EventProcessing.v1.EventHandlers;
using Shuttle.Access.Events.TenantAccessApplication.v1;
using Shuttle.Access.Events.TenantAccessGrant.v1;
using Shuttle.Access.SqlServer;
using Shuttle.Hopper;
using Shuttle.Recall;

namespace Shuttle.Access.Tests.TenantAccess;

/// <summary>
///     Projects the events when they are saved, as is done with immediate consistency.
/// </summary>
public class ProjectingEventStore(FixtureEventStore eventStore, AccessDbContext accessDbContext, IBus bus) : IEventStore
{
    public Task<EventStream> GetAsync(Guid id, Action<EventStreamBuilder>? builder = null, CancellationToken cancellationToken = default)
    {
        return eventStore.GetAsync(id, builder, cancellationToken);
    }

    public Task RemoveAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return eventStore.RemoveAsync(id, cancellationToken);
    }

    public async Task<IEnumerable<EventEnvelope>> SaveAsync(EventStream eventStream, Action<EventStreamBuilder>? builder = null, CancellationToken cancellationToken = default)
    {
        var events = eventStream.GetEvents().Select(item => item.Event).ToList();
        var result = await eventStore.SaveAsync(eventStream, builder, cancellationToken);
        var handler = new TenantAccessHandler(accessDbContext, bus);

        foreach (var @event in events)
        {
            await ProjectAsync(handler, eventStream.Id, @event);
        }

        return result;
    }

    public static async Task ProjectAsync(TenantAccessHandler handler, Guid id, object @event)
    {
        await (@event switch
        {
            Registered => Task.CompletedTask,
            ScopeRegistered value => handler.HandleAsync(GetContext(id, value)),
            Requested value => handler.HandleAsync(GetContext(id, value)),
            Granted value => handler.HandleAsync(GetContext(id, value)),
            Declined value => handler.HandleAsync(GetContext(id, value)),
            Revoked value => handler.HandleAsync(GetContext(id, value)),
            Reviewed value => handler.HandleAsync(GetContext(id, value)),
            ReviewAlerted value => handler.HandleAsync(GetContext(id, value)),
            NotificationReleased value => handler.HandleAsync(GetContext(id, value)),
            _ => throw new InvalidOperationException($"There is no projection for '{@event.GetType().Name}'.")
        });
    }

    private static IEventHandlerContext<T> GetContext<T>(Guid id, T @event) where T : class
    {
        var context = new Mock<IEventHandlerContext<T>>();

        context.Setup(m => m.PrimitiveEvent).Returns(new PrimitiveEvent(id, Guid.NewGuid(), 1, typeof(T).FullName!, [], DateTimeOffset.UtcNow, null, null));
        context.Setup(m => m.Event).Returns(@event);

        return context.Object;
    }
}
