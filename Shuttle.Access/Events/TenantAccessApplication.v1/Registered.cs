namespace Shuttle.Access.Events.TenantAccessApplication.v1;

public class Registered
{
    public string Name { get; set; } = string.Empty;

    /// <summary>
    ///     The identity of the application, which is the only one that may register scopes and act on grants for it.
    /// </summary>
    public Guid IdentityId { get; set; }
}
