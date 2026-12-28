namespace Shuttle.Access;

public interface IEventSubscriptionRepository
{
    /// <summary>
    ///     Adds the message types that have not been registered for the address yet.  An address belongs to the identity that
    ///     registers it first, for as long as that identity exists.
    /// </summary>
    /// <exception cref="DomainException">When the address belongs to another identity.</exception>
    Task RegisterAsync(Guid identityId, string inboxWorkTransportUri, IReadOnlyCollection<string> messageTypes, DateTimeOffset registeredAt, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Returns <c>false</c> when there is no such subscription, or when it does not belong to the given identity.
    /// </summary>
    Task<bool> RemoveAsync(Guid id, Guid? identityId, CancellationToken cancellationToken = default);
}
