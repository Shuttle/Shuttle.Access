namespace Shuttle.Access;

/// <summary>
///     The person who takes a decision on access to a tenant.  The id is used to compare people, since a name can change; the
///     name is what is shown.
/// </summary>
public record TenantAccessActor(Guid IdentityId, string IdentityName);
