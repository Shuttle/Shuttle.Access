using Microsoft.Extensions.Options;
using Shuttle.Contract;
using Shuttle.Mediator;
using Shuttle.Recall;

namespace Shuttle.Access.Application;

/// <summary>
///     Decides on access to the data of a tenant.  The decision is only available once it has been added to the access log, so
///     there is no access when the log cannot be written.
/// </summary>
public class TenantAccessParticipant(IOptions<AccessOptions> accessOptions, IEventStore eventStore, IIdentityQuery identityQuery, ITenantAccessScopeQuery tenantAccessScopeQuery, ITenantAccessGrantQuery tenantAccessGrantQuery, ITenantAccessLogQuery tenantAccessLogQuery, ITenantAccessLogRepository tenantAccessLogRepository, TimeProvider? timeProvider = null) :
    IParticipant<AuthorizeTenantAccess>,
    IParticipant<AddTenantAccessRecords>
{
    private readonly AccessOptions _accessOptions = Guard.AgainstNull(Guard.AgainstNull(accessOptions).Value);
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task HandleAsync(AuthorizeTenantAccess message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        if (!Enum.IsDefined(message.Access))
        {
            throw new ArgumentException("The type of access is not valid.");
        }

        if (message.TenantId == _accessOptions.SystemTenantId)
        {
            throw new ArgumentException("Access to the system tenant is not decided on here.");
        }

        if (!await tenantAccessScopeQuery.OwnsApplicationAsync(message.ApplicationIdentityId, message.Application, cancellationToken))
        {
            throw new TenantAccessRefusedException("The scopes of the application have not been registered by this identity.");
        }

        var scope = await GetScopeAsync(message, cancellationToken);
        var person = await identityQuery.GetTenantAccessPersonAsync(message.IdentityId, cancellationToken);
        var now = _timeProvider.GetUtcNow();
        var isWrite = message.Access != TenantAccessType.Read;
        var entry = new TenantAccessLogEntry(Guid.NewGuid(), now, message.TenantId, message.Application, person.Actor, message.Operation, scope?.Name, isWrite, message.FilterNames);

        // the grants are for the system tenant, so nobody else can use them, even when they are not enforced yet
        if (person.BelongsTo(_accessOptions.SystemTenantId))
        {
            var isPermitted = false;

            if (message.Access != TenantAccessType.Prohibited)
            {
                var grant = scope != null && (!isWrite || scope.IsWriteAvailable)
                    ? await FindGrantAsync(message, scope.Name, isWrite, now, cancellationToken)
                    : null;

                if (grant.HasValue)
                {
                    entry.WithGrant(grant.Value.Id, grant.Value.TicketReference);
                }

                isPermitted = grant.HasValue || !message.IsGrantRequired;
            }

            entry.WithOutcome(isPermitted
                ? TenantAccessOutcome.Allowed
                : message.IsLogOnly
                    ? TenantAccessOutcome.AllowedWithoutGrant
                    : TenantAccessOutcome.Denied);
        }

        await tenantAccessLogRepository.AddAsync(entry, cancellationToken);

        message.Decide(new(entry.Id, entry.Outcome, entry.TenantAccessGrantId));
    }

    public async Task HandleAsync(AddTenantAccessRecords message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        var entry = (await tenantAccessLogQuery.SearchAsync(new Query.TenantAccessLog.Specification().AddId(message.LogId).WithApplicationIdentityId(message.ApplicationIdentityId).IncludeInternal(), cancellationToken)).SingleOrDefault()
                    ?? throw new TenantAccessNotFoundException(message.LogId);

        if (entry.Outcome == TenantAccessOutcome.Denied)
        {
            throw new DomainException("There are no records, since the access was denied.");
        }

        await tenantAccessLogRepository.AddRecordsAsync(message.LogId, message.RecordIds.Distinct().ToList(), cancellationToken);
    }

    // The read model only provides the candidates.  The events decide, since a projection may have failed or be behind, and a
    // grant that has been revoked may never give access.
    private async Task<(Guid Id, string TicketReference)?> FindGrantAsync(AuthorizeTenantAccess message, string scope, bool isWrite, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var candidates = (await tenantAccessGrantQuery.SearchAsync(new Query.TenantAccessGrant.Specification().WithTenantId(message.TenantId).WithApplication(message.Application).IncludeInternal(), cancellationToken))
            .Where(item => item.Status == TenantAccessGrantStatus.Active && item.Scopes.Contains(scope) && (item.IsWriteAllowed || !isWrite))
            // what the tenant has given comes before what the system tenant has given itself
            .OrderBy(item => item.Type == TenantAccessGrantType.Emergency)
            .ThenByDescending(item => item.ExpiresAt);

        foreach (var candidate in candidates)
        {
            var stream = await eventStore.GetAsync(candidate.Id, cancellationToken: cancellationToken);
            var grant = new TenantAccessGrant();

            stream.Apply(grant);

            if (grant.IsAccessAllowed(message.TenantId, scope, isWrite, now))
            {
                return (candidate.Id, grant.TicketReference);
            }
        }

        return null;
    }

    private async Task<Query.TenantAccessScope?> GetScopeAsync(AuthorizeTenantAccess message, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(message.Scope))
        {
            return null;
        }

        return (await tenantAccessScopeQuery.SearchAsync(new Query.TenantAccessScope.Specification().AddNames([message.Scope]).WithApplication(message.Application).WithIdentityId(message.ApplicationIdentityId), cancellationToken)).SingleOrDefault()
               ?? throw new TenantAccessRefusedException("The application has not registered the scope.");
    }
}
