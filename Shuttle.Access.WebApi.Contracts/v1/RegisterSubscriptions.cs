namespace Shuttle.Access.WebApi.Contracts.v1;

/// <summary>
///     Has events of Shuttle.Access sent to the inbox of an application.  It adds to what has been registered already, so it
///     can be repeated each time that the application starts.
/// </summary>
public class RegisterSubscriptions
{
    /// <summary>
    ///     The address of the inbox, as Shuttle.Access has to send to it, e.g. `rabbitmq://./broadsheet-work`.  The inbox has
    ///     to exist.
    /// </summary>
    public string InboxWorkTransportUri { get; set; } = string.Empty;

    /// <summary>
    ///     The full names of the messages, e.g. `Shuttle.Access.Messages.v1.TenantAccessRevoked`.
    /// </summary>
    public List<string> MessageTypes { get; set; } = [];
}
