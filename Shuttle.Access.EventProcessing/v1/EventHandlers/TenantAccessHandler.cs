using Microsoft.EntityFrameworkCore;
using Shuttle.Access.Events.TenantAccessApplication.v1;
using Shuttle.Access.Events.TenantAccessGrant.v1;
using Shuttle.Access.Messages.v1;
using Shuttle.Access.SqlServer;
using Shuttle.Contract;
using Shuttle.Hopper;
using Shuttle.Recall;

namespace Shuttle.Access.EventProcessing.v1.EventHandlers;

/// <summary>
///     The scopes to which access can be given, and the grants.  With immediate consistency, an event that could not be
///     projected is only retried after later events have been, so an earlier event may not undo what a later one has set.
/// </summary>
public class TenantAccessHandler(AccessDbContext accessDbContext, IBus bus) :
    IEventHandler<ScopeRegistered>,
    IEventHandler<Requested>,
    IEventHandler<Granted>,
    IEventHandler<Declined>,
    IEventHandler<Revoked>,
    IEventHandler<Reviewed>,
    IEventHandler<ReviewAlerted>,
    IEventHandler<NotificationReleased>
{
    public async Task HandleAsync(IEventHandlerContext<ScopeRegistered> context, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(context);

        var model = await accessDbContext.TenantAccessScopes.FirstOrDefaultAsync(item => item.Name == context.Event.Name, cancellationToken);

        if (model == null)
        {
            model = new() { Name = context.Event.Name };

            accessDbContext.TenantAccessScopes.Add(model);
        }

        model.Application = context.Event.Application;
        model.IdentityId = context.Event.IdentityId;
        model.Description = context.Event.Description;
        model.IsWriteAvailable = context.Event.IsWriteAvailable;

        await accessDbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<Requested> context, CancellationToken cancellationToken = default)
    {
        var model = await GetOrAddAsync(Guard.AgainstNull(context).PrimitiveEvent.Id, cancellationToken);
        var requested = context.Event;

        model.RequestedAt = requested.RequestedAt;
        model.RequestedBy = requested.RequestedBy;
        model.LapsesAt = requested.LapsesAt;

        // what has been granted may be less than what was requested
        if (!model.GrantedAt.HasValue)
        {
            model.TenantId = requested.TenantId;
            model.Type = (int)requested.Type;
            model.Application = requested.Application;
            model.TicketReference = requested.TicketReference;
            model.Reason = requested.Reason;
            model.Scopes = requested.Scopes;
            model.IsWriteAllowed = requested.IsWriteAllowed;
            model.DurationHours = requested.DurationHours;

            SetEmergency(model, requested.Category, requested.LegalBasis, requested.LegalBasisConfirmedBy);
        }

        await SaveAsync(model, new TenantAccessRequested(), cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<Granted> context, CancellationToken cancellationToken = default)
    {
        var model = await GetOrAddAsync(Guard.AgainstNull(context).PrimitiveEvent.Id, cancellationToken);
        var granted = context.Event;

        model.TenantId = granted.TenantId;
        model.Type = (int)granted.Type;
        model.Application = granted.Application;
        model.TicketReference = granted.TicketReference;
        model.Reason = granted.Reason;
        model.Scopes = granted.Scopes;
        model.IsWriteAllowed = granted.IsWriteAllowed;
        model.DurationHours = granted.DurationHours;
        model.GrantedAt = granted.GrantedAt;
        model.GrantedBy = granted.GrantedBy;
        model.ExpiresAt = granted.ExpiresAt;
        model.ReviewDueAt = model.RevokedAt.HasValue ? model.ReviewDueAt : granted.ReviewDueAt;
        model.IsUnapproved = granted.IsUnapproved;

        SetEmergency(model, granted.Category, granted.LegalBasis, granted.LegalBasisConfirmedBy);

        await SaveAsync(model, new TenantAccessGranted(), cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<Declined> context, CancellationToken cancellationToken = default)
    {
        var model = await GetAsync(Guard.AgainstNull(context).PrimitiveEvent.Id, cancellationToken);

        model.DeclinedAt = context.Event.DeclinedAt;
        model.DeclinedBy = context.Event.DeclinedBy;

        await SaveAsync(model, new TenantAccessDeclined(), cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<Revoked> context, CancellationToken cancellationToken = default)
    {
        var model = await GetAsync(Guard.AgainstNull(context).PrimitiveEvent.Id, cancellationToken);

        model.RevokedAt = context.Event.RevokedAt;
        model.RevokedBy = context.Event.RevokedBy;
        model.ReviewDueAt = context.Event.ReviewDueAt;

        await SaveAsync(model, new TenantAccessRevoked(), cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<Reviewed> context, CancellationToken cancellationToken = default)
    {
        var model = await GetAsync(Guard.AgainstNull(context).PrimitiveEvent.Id, cancellationToken);

        model.ReviewedAt = context.Event.ReviewedAt;
        model.ReviewedBy = context.Event.ReviewedBy;
        model.ReviewOutcome = (int)context.Event.Outcome;
        model.ReviewNotes = context.Event.Notes;

        await SaveAsync(model, new TenantAccessReviewed(), cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<ReviewAlerted> context, CancellationToken cancellationToken = default)
    {
        var model = await GetAsync(Guard.AgainstNull(context).PrimitiveEvent.Id, cancellationToken);

        model.ReviewAlertedAt = context.Event.AlertedAt;

        await accessDbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<NotificationReleased> context, CancellationToken cancellationToken = default)
    {
        var model = await GetAsync(Guard.AgainstNull(context).PrimitiveEvent.Id, cancellationToken);

        model.NotificationReleasedAt = context.Event.ReleasedAt;
        model.NotificationReleasedBy = context.Event.ReleasedBy;

        await SaveAsync(model, new TenantAccessNotificationReleased(), cancellationToken);
    }

    private static void SetEmergency(SqlServer.Models.TenantAccessGrant model, EmergencyAccessCategory? category, string legalBasis, string legalBasisConfirmedBy)
    {
        model.Category = (int?)category;
        // the queries only test for `null`
        model.LegalBasis = string.IsNullOrWhiteSpace(legalBasis) ? null : legalBasis;
        model.LegalBasisConfirmedBy = string.IsNullOrWhiteSpace(legalBasisConfirmedBy) ? null : legalBasisConfirmedBy;
    }

    private async Task SaveAsync<T>(SqlServer.Models.TenantAccessGrant model, T message, CancellationToken cancellationToken) where T : TenantAccessGrantMessage
    {
        await accessDbContext.SaveChangesAsync(cancellationToken);

        message.Id = model.Id;
        message.TenantId = model.TenantId;
        message.Application = model.Application;
        // the same rule as `TenantAccessGrant.IsVisibleToTenant`
        message.IsVisibleToTenant = model.Type != (int)TenantAccessGrantType.Emergency || (model.GrantedAt.HasValue && (model.LegalBasis == null || model.NotificationReleasedAt.HasValue));

        await bus.PublishAsync(message, cancellationToken: cancellationToken);
    }

    private async Task<SqlServer.Models.TenantAccessGrant> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        return (await accessDbContext.TenantAccessGrants.FirstOrDefaultAsync(item => item.Id == id, cancellationToken)).GuardAgainstRecordNotFound(id);
    }

    private async Task<SqlServer.Models.TenantAccessGrant> GetOrAddAsync(Guid id, CancellationToken cancellationToken)
    {
        var model = await accessDbContext.TenantAccessGrants.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (model == null)
        {
            model = new() { Id = id };

            accessDbContext.TenantAccessGrants.Add(model);
        }

        return model;
    }
}
