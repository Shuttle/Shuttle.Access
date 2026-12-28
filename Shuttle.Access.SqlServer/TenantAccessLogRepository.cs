using Microsoft.EntityFrameworkCore;
using Shuttle.Contract;

namespace Shuttle.Access.SqlServer;

public class TenantAccessLogRepository(AccessDbContext accessDbContext) : ITenantAccessLogRepository
{
    public async Task AddAsync(TenantAccessLogEntry entry, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(entry);

        accessDbContext.TenantAccessLogs.Add(new()
        {
            Id = entry.Id,
            AccessedAt = entry.AccessedAt,
            TenantId = entry.TenantId,
            Application = entry.Application,
            TenantAccessGrantId = entry.TenantAccessGrantId,
            TicketReference = entry.TicketReference,
            IdentityId = entry.AccessedBy.IdentityId,
            IdentityName = entry.AccessedBy.IdentityName,
            Operation = entry.Operation,
            Scope = entry.Scope,
            IsWrite = entry.IsWrite,
            Outcome = (int)entry.Outcome,
            FilterNames = entry.FilterNames.ToList()
        });

        await accessDbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task AddRecordsAsync(Guid id, IReadOnlyCollection<Guid> recordIds, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(recordIds);

        var model = (await accessDbContext.TenantAccessLogs.FirstOrDefaultAsync(item => item.Id == id, cancellationToken)).GuardAgainstRecordNotFound(id);

        if (model.RecordCount.HasValue)
        {
            // it has to be safe to retry
            if (model.RecordCount == recordIds.Count && !model.RecordIds.Except(recordIds).Any())
            {
                return;
            }

            throw new DomainException("The records have already been added.");
        }

        model.RecordIds = recordIds.ToList();
        model.RecordCount = recordIds.Count;

        await accessDbContext.SaveChangesAsync(cancellationToken);
    }
}
