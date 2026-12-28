namespace Shuttle.Access.TenantAccess;

/// <summary>
///     A session in the system tenant requested another tenant without the required grant.
/// </summary>
public class TenantAccessGrantRequiredException() : Exception("Access to this tenant requires an active grant that covers this area and action.");
