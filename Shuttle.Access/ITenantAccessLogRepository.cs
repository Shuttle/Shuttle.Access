namespace Shuttle.Access;

/// <summary>
///     Only adds to the access log.  There is deliberately no function to change or delete an entry.
/// </summary>
public interface ITenantAccessLogRepository
{
    Task AddAsync(TenantAccessLogEntry entry, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Adds the identifiers of the records that were returned or changed, which are only known once the access has taken
    ///     place.  They can only be added once.
    /// </summary>
    Task AddRecordsAsync(Guid id, IReadOnlyCollection<Guid> recordIds, CancellationToken cancellationToken = default);
}
