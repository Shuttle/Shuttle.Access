namespace Shuttle.Access;

/// <summary>
///     The grant does not exist, or whoever asked may not know that it does.
/// </summary>
public class TenantAccessNotFoundException(Guid id) : Exception($"Could not find a tenant access grant with id '{id}'.");
