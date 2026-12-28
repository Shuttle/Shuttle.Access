namespace Shuttle.Access.Messages.v1;

/// <summary>
///     Published when a tenant access grant has changed.  The details have to be requested from the web API.
/// </summary>
public abstract class TenantAccessGrantMessage
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Application { get; set; } = string.Empty;

    /// <summary>
    ///     The tenant may not be told about this when the value is <c>false</c>.
    /// </summary>
    public bool IsVisibleToTenant { get; set; }
}
