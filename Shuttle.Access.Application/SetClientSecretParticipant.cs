using Shuttle.Contract;
using Shuttle.Mediator;
using Shuttle.Recall;

namespace Shuttle.Access.Application;

public class SetClientSecretParticipant(IEventStore eventStore) : IParticipant<SetClientSecret>
{
    public async Task HandleAsync(SetClientSecret message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        var stream = await eventStore.GetAsync(message.Id, cancellationToken);

        if (stream.IsEmpty)
        {
            return;
        }

        var client = stream.Get<Client>();

        stream.Add(client.SetSecret(message.SecretHash, DateTimeOffset.UtcNow, message.ExpiresAt));

        await eventStore.SaveAsync(stream, builder => builder.Audit(message), cancellationToken);
    }
}
