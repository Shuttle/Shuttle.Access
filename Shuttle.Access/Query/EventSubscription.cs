using Shuttle.Contract;

namespace Shuttle.Access.Query;

public class EventSubscription
{
    public Guid Id { get; set; }
    public Guid IdentityId { get; set; }

    /// <summary>
    ///     Empty when the identity has been removed, in which case nothing is sent anymore.
    /// </summary>
    public string IdentityName { get; set; } = string.Empty;

    public string MessageType { get; set; } = string.Empty;
    public string InboxWorkTransportUri { get; set; } = string.Empty;
    public DateTimeOffset RegisteredAt { get; set; }

    public class Specification : Specification<Specification>
    {
        public Guid? IdentityId { get; private set; }
        public string MessageType { get; private set; } = string.Empty;
        public bool ShouldExcludeRemovedIdentities { get; private set; }

        public Specification ExcludeRemovedIdentities()
        {
            ShouldExcludeRemovedIdentities = true;

            return this;
        }

        public Specification WithIdentityId(Guid identityId)
        {
            IdentityId = Guard.AgainstEmpty(identityId);

            return this;
        }

        public Specification WithMessageType(string messageType)
        {
            MessageType = Guard.AgainstEmpty(messageType);

            return this;
        }
    }
}
