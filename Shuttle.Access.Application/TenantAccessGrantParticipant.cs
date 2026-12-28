using Microsoft.Extensions.Options;
using Shuttle.Access.Events.TenantAccessGrant.v1;
using Shuttle.Contract;
using Shuttle.Mediator;
using Shuttle.Recall;

namespace Shuttle.Access.Application;

/// <summary>
///     Changes a tenant access grant.  These are written to the grant's event stream directly, whatever the consistency mode:
///     whoever gives or revokes access has to know whether that succeeded.
/// </summary>
public class TenantAccessGrantParticipant(IOptions<AccessOptions> accessOptions, IEventStore eventStore, IIdentityQuery identityQuery, ITenantQuery tenantQuery, ITenantAccessScopeQuery tenantAccessScopeQuery, TimeProvider? timeProvider = null) :
    IParticipant<GrantTenantAccess>,
    IParticipant<RequestTenantAccess>,
    IParticipant<RequestEmergencyTenantAccess>,
    IParticipant<ApproveTenantAccess>,
    IParticipant<DeclineTenantAccess>,
    IParticipant<RevokeTenantAccess>,
    IParticipant<ActivateEmergencyTenantAccess>,
    IParticipant<ReviewEmergencyTenantAccess>,
    IParticipant<ReleaseTenantAccessNotification>,
    IParticipant<RecordTenantAccessReviewAlert>
{
    private readonly AccessOptions _accessOptions = Guard.AgainstNull(Guard.AgainstNull(accessOptions).Value);
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task HandleAsync(GrantTenantAccess message, CancellationToken cancellationToken = default)
    {
        var person = await GetPersonAsync(Guard.AgainstNull(message), cancellationToken);

        GuardAgainstOutsideTenant(person, message.TenantId);

        await CreateAsync(message, message.TenantId, message.Details, (grant, now) => grant.Grant(message.TenantId, message.Details.TicketReference, message.Details.Reason, message.Details.Scopes, message.Details.IsWriteAllowed, message.Details.DurationHours, _accessOptions.TenantAccess, now, person.Actor), cancellationToken);
    }

    public async Task HandleAsync(RequestTenantAccess message, CancellationToken cancellationToken = default)
    {
        var person = await GetPersonAsync(Guard.AgainstNull(message), cancellationToken);

        GuardAgainstOutsideSystemTenant(person);

        await CreateAsync(message, message.TenantId, message.Details, (grant, now) => grant.Request(message.TenantId, message.Details.TicketReference, message.Details.Reason, message.Details.Scopes, message.Details.IsWriteAllowed, message.Details.DurationHours, _accessOptions.TenantAccess, now, person.Actor), cancellationToken);
    }

    public async Task HandleAsync(RequestEmergencyTenantAccess message, CancellationToken cancellationToken = default)
    {
        var person = await GetPersonAsync(Guard.AgainstNull(message), cancellationToken);

        GuardAgainstOutsideSystemTenant(person);

        await CreateAsync(message, message.TenantId, message.Details, (grant, now) => grant.RequestEmergency(message.TenantId, message.Category, message.Details.TicketReference, message.Details.Reason, message.Details.Scopes, message.Details.IsWriteAllowed, message.Details.DurationHours, message.LegalBasis, message.LegalBasisConfirmedBy, _accessOptions.TenantAccess, now, person.Actor), cancellationToken);
    }

    public async Task HandleAsync(ApproveTenantAccess message, CancellationToken cancellationToken = default)
    {
        await DecideAsync(message, (grant, now, actor) => grant.Approve(message.Scopes ?? grant.Scopes, message.IsWriteAllowed ?? grant.IsWriteAllowed, message.DurationHours ?? grant.DurationHours, _accessOptions.TenantAccess, now, actor), cancellationToken);
    }

    public async Task HandleAsync(DeclineTenantAccess message, CancellationToken cancellationToken = default)
    {
        await DecideAsync(message, (grant, now, actor) => grant.Decline(now, actor), cancellationToken);
    }

    public async Task HandleAsync(ActivateEmergencyTenantAccess message, CancellationToken cancellationToken = default)
    {
        await ChangeAsync(message, (grant, now, person) =>
        {
            GuardAgainstOutsideSystemTenant(person);

            return grant.Activate(_accessOptions.TenantAccess, now, person.Actor);
        }, cancellationToken);
    }

    public async Task HandleAsync(ReviewEmergencyTenantAccess message, CancellationToken cancellationToken = default)
    {
        await ChangeAsync(message, (grant, now, person) =>
        {
            GuardAgainstOutsideSystemTenant(person);

            return grant.Review(message.Outcome, message.Notes, now, person.Actor);
        }, cancellationToken);
    }

    public async Task HandleAsync(ReleaseTenantAccessNotification message, CancellationToken cancellationToken = default)
    {
        await ChangeAsync(message, (grant, now, person) =>
        {
            GuardAgainstOutsideSystemTenant(person);

            return grant.ReleaseNotification(now, person.Actor);
        }, cancellationToken);
    }

    // Ending access only reduces it, so it is available to the tenant as well as to the system tenant.
    public async Task HandleAsync(RevokeTenantAccess message, CancellationToken cancellationToken = default)
    {
        await ChangeAsync(message, (grant, now, person) =>
        {
            if (!person.BelongsTo(_accessOptions.SystemTenantId))
            {
                // whether the grant exists may not be disclosed
                if (!person.BelongsTo(grant.TenantId) || !grant.IsVisibleToTenant)
                {
                    throw new TenantAccessNotFoundException(message.Id);
                }
            }

            return grant.Revoke(now, person.Actor);
        }, cancellationToken);
    }

    public async Task HandleAsync(RecordTenantAccessReviewAlert message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        var (stream, grant) = await LoadAsync(message.Id, message.ApplicationIdentityId, cancellationToken);

        stream.Add(grant.RecordReviewAlert(_timeProvider.GetUtcNow()));

        await eventStore.SaveAsync(stream, builder => builder.Audit(message), cancellationToken);
    }

    // The tenant decides on a request for its data, and the system tenant on an emergency.
    private async Task DecideAsync(TenantAccessGrantMessage message, Func<TenantAccessGrant, DateTimeOffset, TenantAccessActor, object> decide, CancellationToken cancellationToken)
    {
        await ChangeAsync(message, (grant, now, person) =>
        {
            if (grant.Type == TenantAccessGrantType.Emergency)
            {
                GuardAgainstOutsideSystemTenant(person);
            }
            else
            {
                GuardAgainstOutsideTenant(person, grant.TenantId);
            }

            return decide(grant, now, person.Actor);
        }, cancellationToken);
    }

    private async Task CreateAsync(TenantAccessGrantMessage message, Guid tenantId, TenantAccessDetails details, Func<TenantAccessGrant, DateTimeOffset, object> create, CancellationToken cancellationToken)
    {
        if (tenantId == Guid.Empty || tenantId == _accessOptions.SystemTenantId || await tenantQuery.CountAsync(new Query.Tenant.Specification().AddId(tenantId).IncludeActiveOnly(), cancellationToken) == 0)
        {
            throw new ArgumentException("An active tenant, other than the system tenant, is required.");
        }

        var stream = await eventStore.GetAsync(message.Id, cancellationToken: cancellationToken);

        if (!stream.IsEmpty)
        {
            throw new DomainException("The grant already exists.");
        }

        var @event = create(new(), _timeProvider.GetUtcNow());

        // after the values have been validated, so that the names of the scopes are known to be valid
        var scopes = (await tenantAccessScopeQuery.SearchAsync(new Query.TenantAccessScope.Specification().AddNames(details.Scopes).WithIdentityId(message.ApplicationIdentityId ?? Guid.Empty), cancellationToken)).ToList();

        if (details.Scopes.Except(scopes.Select(item => item.Name), StringComparer.Ordinal).Any())
        {
            throw new TenantAccessRefusedException("Access can only be given to scopes that the application has registered.");
        }

        if (details.IsWriteAllowed && !scopes.Any(item => item.IsWriteAvailable))
        {
            throw new ArgumentException("Write access is not available for any of the scopes.");
        }

        stream.Add(@event);

        await eventStore.SaveAsync(stream, builder => builder.Audit(message), cancellationToken);
    }

    private async Task ChangeAsync(TenantAccessGrantMessage message, Func<TenantAccessGrant, DateTimeOffset, Person, object?> change, CancellationToken cancellationToken)
    {
        var person = await GetPersonAsync(Guard.AgainstNull(message), cancellationToken);
        var (stream, grant) = await LoadAsync(message.Id, message.ApplicationIdentityId, cancellationToken);
        var @event = change(grant, _timeProvider.GetUtcNow(), person);

        if (@event == null)
        {
            return;
        }

        stream.Add(@event);

        await eventStore.SaveAsync(stream, builder => builder.Audit(message), cancellationToken);
    }

    private async Task<(EventStream Stream, TenantAccessGrant Grant)> LoadAsync(Guid id, Guid? applicationIdentityId, CancellationToken cancellationToken)
    {
        var stream = await eventStore.GetAsync(id, cancellationToken: cancellationToken);

        // the id may be that of something else
        if (stream.GetEvents(EventStream.EventRegistrationType.All).FirstOrDefault()?.Event is not (Requested or Granted))
        {
            throw new TenantAccessNotFoundException(id);
        }

        var grant = new TenantAccessGrant();

        stream.Apply(grant);

        // an application does not get to know about the grants of another
        if (applicationIdentityId.HasValue && await tenantAccessScopeQuery.CountAsync(new Query.TenantAccessScope.Specification().WithApplication(grant.Application).WithIdentityId(applicationIdentityId.Value), cancellationToken) == 0)
        {
            throw new TenantAccessNotFoundException(id);
        }

        return (stream, grant);
    }

    private async Task<Person> GetPersonAsync(TenantAccessGrantMessage message, CancellationToken cancellationToken)
    {
        var identity = message.IdentityId == Guid.Empty
            ? null
            : (await identityQuery.SearchAsync(new Query.Identity.Specification().AddId(message.IdentityId).IncludeTenants().IncludeRoles(), cancellationToken)).SingleOrDefault();

        // a role in a tenant gives as much access as belonging to it does
        return identity != null
            ? new(new(identity.Id, identity.Name), identity.Tenants.Select(item => item.Id).Union(identity.Roles.Select(item => item.TenantId)).ToHashSet())
            : throw new TenantAccessRefusedException("The identity on whose behalf the application is acting is not known.");
    }

    private void GuardAgainstOutsideSystemTenant(Person person)
    {
        if (!person.BelongsTo(_accessOptions.SystemTenantId))
        {
            throw new TenantAccessRefusedException("This is only available to someone who belongs to the system tenant.");
        }
    }

    // Whoever could use the access may not be the one to give it.
    private void GuardAgainstOutsideTenant(Person person, Guid tenantId)
    {
        if (person.BelongsTo(_accessOptions.SystemTenantId))
        {
            throw new TenantAccessRefusedException("Someone who belongs to the system tenant cannot decide on access to another tenant.");
        }

        if (!person.BelongsTo(tenantId))
        {
            throw new TenantAccessRefusedException("Access can only be decided on by someone who belongs to the tenant.");
        }
    }

    private record Person(TenantAccessActor Actor, IReadOnlySet<Guid> TenantIds)
    {
        public bool BelongsTo(Guid tenantId)
        {
            return TenantIds.Contains(tenantId);
        }
    }
}
