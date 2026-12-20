using Shuttle.Contract;
using Shuttle.Mediator;
using Shuttle.Recall;

namespace Shuttle.Access.Application;

public class SetClientConfigurationParticipant(IEventStore eventStore) : IParticipant<SetClientConfiguration>
{
    public async Task HandleAsync(SetClientConfiguration message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        var stream = await eventStore.GetAsync(message.Id, cancellationToken);

        if (stream.IsEmpty)
        {
            return;
        }

        var client = stream.Get<Client>();

        foreach (var @event in client.Configure(message.Configuration))
        {
            stream.Add(@event);
        }

        if (!stream.ShouldSave())
        {
            return;
        }

        await eventStore.SaveAsync(stream, builder => builder.Audit(message), cancellationToken);
    }
}
