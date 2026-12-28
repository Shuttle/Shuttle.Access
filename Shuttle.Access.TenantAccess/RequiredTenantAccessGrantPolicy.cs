namespace Shuttle.Access.TenantAccess;

/// <summary>
///     The default: a grant is always needed.
/// </summary>
public class RequiredTenantAccessGrantPolicy : ITenantAccessGrantPolicy
{
    public Task<bool> IsGrantRequiredAsync(Guid tenantId, string scope, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(true);
    }
}
