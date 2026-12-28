using Shuttle.Contract;

namespace Shuttle.Access.Application;

public class RegisterEventSubscriptions(Guid identityId, string inboxWorkTransportUri, IReadOnlyCollection<string> messageTypes)
{
    public Guid IdentityId { get; } = Guard.AgainstEmpty(identityId);
    public string InboxWorkTransportUri { get; } = inboxWorkTransportUri;
    public IReadOnlyCollection<string> MessageTypes { get; } = Guard.AgainstNull(messageTypes);
}
