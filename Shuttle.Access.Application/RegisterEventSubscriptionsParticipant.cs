using Shuttle.Contract;
using Shuttle.Mediator;

namespace Shuttle.Access.Application;

public class RegisterEventSubscriptionsParticipant(IEventSubscriptionPolicy eventSubscriptionPolicy, IEventSubscriptionRepository eventSubscriptionRepository, TimeProvider? timeProvider = null) : IParticipant<RegisterEventSubscriptions>
{
    public async Task HandleAsync(RegisterEventSubscriptions message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        if (message.MessageTypes.Count == 0)
        {
            throw new ArgumentException("At least one message type is required.");
        }

        if (message.MessageTypes.Any(messageType => !eventSubscriptionPolicy.MessageTypes.Contains(messageType)))
        {
            throw new ArgumentException($"Only these message types may be subscribed to: {string.Join(", ", eventSubscriptionPolicy.MessageTypes)}.");
        }

        var inboxWorkTransportUri = eventSubscriptionPolicy.GetInboxWorkTransportUri(message.InboxWorkTransportUri);

        await eventSubscriptionRepository.RegisterAsync(message.IdentityId, inboxWorkTransportUri, message.MessageTypes, (timeProvider ?? TimeProvider.System).GetUtcNow(), cancellationToken);
    }
}
