namespace Shuttle.Access;

/// <param name="Name">The name, which starts with the application, e.g. `broadsheet://employees`.</param>
/// <param name="Description">Describes the area to whoever gives access to it.</param>
/// <param name="IsWriteAvailable">Whether write access to the area can be given at all.</param>
public record TenantAccessScopeRegistration(string Name, string Description, bool IsWriteAvailable);
