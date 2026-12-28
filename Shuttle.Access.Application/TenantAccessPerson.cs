namespace Shuttle.Access.Application;

/// <summary>
///     The person on whose behalf an application is acting, and the tenants that the person belongs to.
/// </summary>
internal record TenantAccessPerson(TenantAccessActor Actor, IReadOnlySet<Guid> TenantIds)
{
    public bool BelongsTo(Guid tenantId)
    {
        return TenantIds.Contains(tenantId);
    }
}
