using Shuttle.Contract;

namespace Shuttle.Access.Application;

/// <summary>
///     Adds the identifiers of the records that were returned or changed to an entry of the access log.
/// </summary>
public class AddTenantAccessRecords(Guid logId, Guid applicationIdentityId, IReadOnlyCollection<Guid> recordIds)
{
    public Guid LogId { get; } = Guard.AgainstEmpty(logId);
    public Guid ApplicationIdentityId { get; } = Guard.AgainstEmpty(applicationIdentityId);
    public IReadOnlyCollection<Guid> RecordIds { get; } = Guard.AgainstNull(recordIds);
}
