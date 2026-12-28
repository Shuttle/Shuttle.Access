namespace Shuttle.Access;

/// <summary>
///     Determines what may be subscribed to, and to where it may be sent.  Shuttle.Access sends with its own credentials, so
///     neither may be left to whoever subscribes.
/// </summary>
public interface IEventSubscriptionPolicy
{
    /// <summary>
    ///     The full names of the messages that may be subscribed to.
    /// </summary>
    IReadOnlyCollection<string> MessageTypes { get; }

    /// <summary>
    ///     Returns the address in the form in which it is stored.
    /// </summary>
    /// <exception cref="ArgumentException">When nothing may be sent to the address.</exception>
    string GetInboxWorkTransportUri(string uri);
}
