namespace Shuttle.Access.WebApi.Contracts.v1;

/// <summary>
///     Asks whether someone in the system tenant may access the data of another tenant.  The answer is added to the access
///     log, which is shown to the tenant, so no field may contain personal data or a search term.
/// </summary>
public class AuthorizeTenantAccess
{
    /// <summary>
    ///     The identity of the person on whose behalf the application is acting.
    /// </summary>
    public Guid IdentityId { get; set; }

    /// <summary>
    ///     The tenant to which the data belongs.
    /// </summary>
    public Guid TenantId { get; set; }

    /// <summary>
    ///     The part of the scopes before `://`, e.g. `broadsheet`.
    /// </summary>
    public string Application { get; set; } = string.Empty;

    /// <summary>
    ///     The area that the data belongs to, e.g. `broadsheet://employees`.  Without a scope the access is only allowed when
    ///     <see cref="IsGrantRequired" /> is <c>false</c>.
    /// </summary>
    public string? Scope { get; set; }

    /// <summary>
    ///     1 = Read; 2 = Write; 3 = Prohibited, which is never allowed.
    /// </summary>
    public int Access { get; set; }

    /// <summary>
    ///     What the application is about to do, e.g. the name of an endpoint.
    /// </summary>
    public string Operation { get; set; } = string.Empty;

    /// <summary>
    ///     <c>false</c> when the application has determined that no grant is needed, so that the access is only logged.
    /// </summary>
    public bool IsGrantRequired { get; set; } = true;

    /// <summary>
    ///     The application does not enforce the grants yet: what would have been denied is allowed, and logged as such.
    /// </summary>
    public bool IsLogOnly { get; set; }

    /// <summary>
    ///     The names of the filters that are used, but never their values.
    /// </summary>
    public List<string> FilterNames { get; set; } = [];
}
