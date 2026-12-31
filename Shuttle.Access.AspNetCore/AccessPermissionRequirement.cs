using Shuttle.Contract;

namespace Shuttle.Access.AspNetCore;

/// <summary>
///     Requires any one of the given permissions in the active tenant.  Every requirement of an endpoint has to be satisfied.
/// </summary>
public class AccessPermissionRequirement(params string[] permissions)
{
    public IReadOnlyList<string> Permissions { get; } = Guard.AgainstEmpty(permissions).Select(permission => Guard.AgainstEmpty(permission)).ToList();
}
