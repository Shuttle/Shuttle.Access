namespace Shuttle.Access.Application;

/// <summary>
///     What is requested or given.  The values are validated by <see cref="TenantAccessGrant" />.
/// </summary>
public record TenantAccessDetails(string TicketReference, string Reason, IReadOnlyCollection<string> Scopes, bool IsWriteAllowed, int DurationHours);
