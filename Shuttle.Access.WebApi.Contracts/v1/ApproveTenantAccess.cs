namespace Shuttle.Access.WebApi.Contracts.v1;

/// <summary>
///     Whatever is left out is as it was requested.  It may be less than what was requested, but not more.
/// </summary>
public class ApproveTenantAccess
{
    /// <summary>
    ///     The identity of the person on whose behalf the application is acting.
    /// </summary>
    public Guid IdentityId { get; set; }

    public List<string>? Scopes { get; set; }
    public bool? IsWriteAllowed { get; set; }
    public int? DurationHours { get; set; }
}
