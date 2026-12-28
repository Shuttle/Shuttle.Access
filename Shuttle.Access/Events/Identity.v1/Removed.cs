namespace Shuttle.Access.Events.Identity.v1;

public class Removed
{
    /// <summary>
    ///     The name at the time of the removal, which is no longer available elsewhere once the row has been removed; empty for
    ///     an event that was stored before the name was added to it.
    /// </summary>
    public string Name { get; set; } = string.Empty;
}
