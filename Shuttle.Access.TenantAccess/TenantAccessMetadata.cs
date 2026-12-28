namespace Shuttle.Access.TenantAccess;

/// <summary>
///     Declares how the system tenant uses an endpoint for the data of another tenant.
/// </summary>
/// <param name="Scope">The name of the scope that has to be granted, or `null` when no grant is required.</param>
/// <param name="Access">What the endpoint does with the data.</param>
/// <param name="IsLogged">Whether the access is logged, which may only be omitted when no grant is required.</param>
public record TenantAccessMetadata(string? Scope, TenantAccessType Access, bool IsLogged = true);
