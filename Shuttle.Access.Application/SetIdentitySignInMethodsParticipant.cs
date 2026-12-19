using Shuttle.Contract;
using Shuttle.Mediator;
using Shuttle.Recall;

namespace Shuttle.Access.Application;

public class SetIdentitySignInMethodsParticipant(IEventStore eventStore, TimeProvider? timeProvider = null) : IParticipant<SetIdentitySignInMethods>
{
    private readonly IEventStore _eventStore = Guard.AgainstNull(eventStore);
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task HandleAsync(SetIdentitySignInMethods message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        var identity = new Identity();
        var stream = await _eventStore.GetAsync(message.Id, cancellationToken);

        stream.Apply(identity);

        if (stream.IsEmpty || identity.Removed)
        {
            throw new ApplicationException(string.Format(Access.Resources.IdentityNotFoundException, message.Id));
        }

        // always recorded, even when unchanged, so that saving the sign-in methods also brings a stale read model in line
        foreach (var @event in identity.SetSignInMethods(message.SignInMethods, _timeProvider.GetUtcNow()))
        {
            stream.Add(@event);
        }

        await _eventStore.SaveAsync(stream, builder => builder.Audit(message), cancellationToken);
    }
}
