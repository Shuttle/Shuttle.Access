namespace Shuttle.Access.TenantAccess;

/// <summary>
///     Whether a grant is needed for the scope of an endpoint.  The access is logged either way, and what is prohibited remains
///     prohibited.
/// </summary>
public interface ITenantAccessGrantPolicy
{
    Task<bool> IsGrantRequiredAsync(Guid tenantId, string scope, CancellationToken cancellationToken = default);
}
