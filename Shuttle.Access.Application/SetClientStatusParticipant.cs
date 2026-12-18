using Shuttle.Contract;
using Shuttle.Mediator;
using Shuttle.Recall;
using Shuttle.Recall.SqlServer.Storage;

namespace Shuttle.Access.Application;

public class SetClientStatusParticipant(IEventStore eventStore, IIdKeyRepository idKeyRepository) : IParticipant<SetClientStatus>
{
    public async Task HandleAsync(SetClientStatus message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        var stream = await eventStore.GetAsync(message.Id, cancellationToken);

        if (stream.IsEmpty)
        {
            return;
        }

        var client = stream.Get<Client>();

        if (client.Status == message.Status)
        {
            return;
        }

        switch (message.Status)
        {
            case ClientStatus.Active:
            {
                stream.Add(client.Activate());
                break;
            }
            case ClientStatus.Deactivated:
            {
                stream.Add(client.Deactivate());
                break;
            }
            case ClientStatus.Removed:
            {
                stream.Add(client.Remove());

                // the client id may be registered again, as a new client with a new id
                await idKeyRepository.RemoveAsync(message.Id, cancellationToken);
                break;
            }
        }

        await eventStore.SaveAsync(stream, builder => builder.Audit(message), cancellationToken);
    }
}
