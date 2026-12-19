using Shuttle.Contract;
using Shuttle.Mediator;
using Shuttle.Recall;

namespace Shuttle.Access.Application;

public class AllowLegacyPasswordSignInParticipant(IEventStore eventStore, TimeProvider? timeProvider = null) : IParticipant<AllowLegacyPasswordSignIn>
{
    private readonly IEventStore _eventStore = Guard.AgainstNull(eventStore);
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task HandleAsync(AllowLegacyPasswordSignIn message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        var identity = new Identity();
        var stream = await _eventStore.GetAsync(message.Id, cancellationToken);

        stream.Apply(identity);

        if (stream.IsEmpty || identity.Removed || !identity.HasLegacySignInMethods || identity.AllowsSignInMethod(IdentitySignInMethods.Password))
        {
            return;
        }

        foreach (var @event in identity.SetSignInMethods(identity.SignInMethods | IdentitySignInMethods.Password, _timeProvider.GetUtcNow()))
        {
            stream.Add(@event);
        }

        await _eventStore.SaveAsync(stream, builder => builder.Audit(message), cancellationToken);

        message.Allow();
    }
}
