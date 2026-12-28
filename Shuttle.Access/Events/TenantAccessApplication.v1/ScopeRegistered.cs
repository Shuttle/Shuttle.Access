namespace Shuttle.Access.Events.TenantAccessApplication.v1;

/// <summary>
///     A scope has been added, or its description or availability has changed.
/// </summary>
public class ScopeRegistered
{
    public string Application { get; set; } = string.Empty;
    public Guid IdentityId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool IsWriteAvailable { get; set; }
}
