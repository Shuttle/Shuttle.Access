using System.Text.RegularExpressions;
using Shuttle.Contract;

namespace Shuttle.Access;

/// <summary>
///     An access, or an attempt, to the data of a tenant.  The log is shown to the tenant, so it may not contain any personal
///     data of the records, or search terms.
/// </summary>
public partial class TenantAccessLogEntry
{
    public const int MaximumOperationLength = 260;
    public const int MaximumFilterNameLength = 100;

    public TenantAccessLogEntry(Guid id, DateTimeOffset accessedAt, Guid tenantId, string application, TenantAccessActor accessedBy, string operation, string? scope, bool isWrite, IReadOnlyCollection<string>? filterNames)
    {
        Id = Guard.AgainstEmpty(id);
        AccessedAt = accessedAt;
        TenantId = tenantId != Guid.Empty ? tenantId : throw new ArgumentException("A tenant is required.");
        Application = Guard.AgainstEmpty(application);
        AccessedBy = Guard.AgainstNull(accessedBy);
        Operation = (operation ?? string.Empty).Trim();
        Scope = scope;
        IsWrite = isWrite;
        FilterNames = (filterNames ?? []).Distinct().ToList();

        if (Operation.Length is 0 or > MaximumOperationLength)
        {
            throw new ArgumentException($"An operation of no more than {MaximumOperationLength} characters is required.");
        }

        // a value, such as a name or an e-mail address, that is sent by mistake is not repeated in the message either
        if (FilterNames.Any(item => item is not { Length: <= MaximumFilterNameLength } || !FilterNameExpression().IsMatch(item)))
        {
            throw new ArgumentException($"The filter names may only consist of letters, digits, '.' and '_', and may not be longer than {MaximumFilterNameLength} characters.");
        }
    }

    public Guid Id { get; }
    public DateTimeOffset AccessedAt { get; }
    public Guid TenantId { get; }
    public string Application { get; }
    public TenantAccessActor AccessedBy { get; }
    public string Operation { get; }
    public string? Scope { get; }
    public bool IsWrite { get; }
    public IReadOnlyCollection<string> FilterNames { get; }
    public TenantAccessOutcome Outcome { get; private set; } = TenantAccessOutcome.Denied;
    public Guid? TenantAccessGrantId { get; private set; }
    public string? TicketReference { get; private set; }

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_.]*\z")]
    private static partial Regex FilterNameExpression();

    public TenantAccessLogEntry WithGrant(Guid tenantAccessGrantId, string ticketReference)
    {
        TenantAccessGrantId = Guard.AgainstEmpty(tenantAccessGrantId);
        TicketReference = Guard.AgainstEmpty(ticketReference);

        return this;
    }

    public TenantAccessLogEntry WithOutcome(TenantAccessOutcome outcome)
    {
        Outcome = outcome;

        return this;
    }
}
