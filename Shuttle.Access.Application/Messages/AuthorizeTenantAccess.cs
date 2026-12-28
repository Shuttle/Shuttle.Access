using Shuttle.Contract;

namespace Shuttle.Access.Application;

/// <summary>
///     Decides whether someone in the system tenant may access the data of another tenant, and adds that to the access log.
/// </summary>
/// <param name="applicationIdentityId">The identity of the application that asks.</param>
/// <param name="identityId">The identity of the person who wants access.</param>
/// <param name="tenantId">The tenant to which the data belongs.</param>
/// <param name="application">The application, e.g. `broadsheet`.</param>
/// <param name="operation">What the application is about to do, e.g. the name of an endpoint.</param>
/// <param name="access">Whether the data will be read or changed.</param>
public class AuthorizeTenantAccess(Guid applicationIdentityId, Guid identityId, Guid tenantId, string application, string operation, TenantAccessType access)
{
    public Guid ApplicationIdentityId { get; } = Guard.AgainstEmpty(applicationIdentityId);
    public Guid IdentityId { get; } = identityId;
    public Guid TenantId { get; } = tenantId;
    public string Application { get; } = application;
    public string Operation { get; } = operation;
    public TenantAccessType Access { get; } = access;

    /// <summary>
    ///     The area that the data belongs to.  Without a scope there cannot be a grant, so the access is only allowed when
    ///     <see cref="IsGrantRequired" /> is <c>false</c>.
    /// </summary>
    public string? Scope { get; init; }

    /// <summary>
    ///     When <c>false</c> the application has determined that no grant is needed, and the access is only logged.
    /// </summary>
    public bool IsGrantRequired { get; init; } = true;

    /// <summary>
    ///     The application does not enforce the grants yet: what would have been denied is allowed, and logged as such.
    /// </summary>
    public bool IsLogOnly { get; init; }

    /// <summary>
    ///     The names of the filters that are used, but never their values.
    /// </summary>
    public IReadOnlyCollection<string> FilterNames { get; init; } = [];

    /// <summary>
    ///     Only available once the message has been handled.
    /// </summary>
    public TenantAccessDecision? Decision { get; private set; }

    public void Decide(TenantAccessDecision decision)
    {
        Decision = Guard.AgainstNull(decision);
    }
}
