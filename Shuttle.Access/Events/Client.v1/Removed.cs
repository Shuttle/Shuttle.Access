namespace Shuttle.Access.Events.Client.v1;

public class Removed
{
    /// <summary>
    ///     The client id at the time of the removal, which is no longer available elsewhere once the row has been removed; empty for
    ///     an event that was stored before the client id was added to it.
    /// </summary>
    public string ClientId { get; set; } = string.Empty;
}
