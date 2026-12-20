using Shuttle.Contract;
using Shuttle.Mediator;
using Shuttle.Recall;
using Shuttle.Recall.SqlServer.Storage;

namespace Shuttle.Access.Application;

public class RemoveIdentityExternalLoginParticipant(IEventStore eventStore, IIdKeyRepository idKeyRepository) : IParticipant<RemoveIdentityExternalLogin>
{
    private readonly IEventStore _eventStore = Guard.AgainstNull(eventStore);
    private readonly IIdKeyRepository _idKeyRepository = Guard.AgainstNull(idKeyRepository);

    public async Task HandleAsync(RemoveIdentityExternalLogin message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        var identity = new Identity();
        var stream = await _eventStore.GetAsync(message.Id, cancellationToken);

        stream.Apply(identity);

        if (!identity.HasExternalLogin(message.Method, message.Provider, message.Subject))
        {
            return;
        }

        stream.Add(identity.UnlinkExternalLogin(message.Method, message.Provider, message.Subject));

        await _idKeyRepository.RemoveAsync(new IdentityExternalLogin(message.Method, message.Provider, message.Subject).Key(), cancellationToken);

        await _eventStore.SaveAsync(stream, builder => builder.Audit(message), cancellationToken);
    }
}
