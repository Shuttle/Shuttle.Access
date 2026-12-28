namespace Shuttle.Access.TenantAccess;

/// <summary>
///     A record that was returned or changed; the tenant is only known when the result contains it.
/// </summary>
public record TenantAccessRecord(Guid Id, Guid? TenantId);
