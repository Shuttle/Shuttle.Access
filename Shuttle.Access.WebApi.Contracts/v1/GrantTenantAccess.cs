namespace Shuttle.Access.WebApi.Contracts.v1;

/// <summary>
///     Someone who belongs to the tenant gives access.
/// </summary>
public class GrantTenantAccess
{
    /// <summary>
    ///     The identity of the person on whose behalf the application is acting.
    /// </summary>
    public Guid IdentityId { get; set; }

    public Guid TenantId { get; set; }
    public string TicketReference { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;

    /// <summary>
    ///     The names of scopes that the application has registered, e.g. `broadsheet://employees`.
    /// </summary>
    public List<string> Scopes { get; set; } = [];

    public bool IsWriteAllowed { get; set; }
    public int DurationHours { get; set; }
}
