using Asp.Versioning;
using Asp.Versioning.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Shuttle.Access.Application;
using Shuttle.Access.AspNetCore;
using Shuttle.Access.Query;
using Shuttle.Access.WebApi.Contracts.v1;
using Shuttle.Mediator;
using ApproveTenantAccess = Shuttle.Access.WebApi.Contracts.v1.ApproveTenantAccess;
using GrantTenantAccess = Shuttle.Access.WebApi.Contracts.v1.GrantTenantAccess;
using RegisterTenantAccessScopes = Shuttle.Access.WebApi.Contracts.v1.RegisterTenantAccessScopes;
using RequestEmergencyTenantAccess = Shuttle.Access.WebApi.Contracts.v1.RequestEmergencyTenantAccess;
using RequestTenantAccess = Shuttle.Access.WebApi.Contracts.v1.RequestTenantAccess;
using ReviewEmergencyTenantAccess = Shuttle.Access.WebApi.Contracts.v1.ReviewEmergencyTenantAccess;

namespace Shuttle.Access.WebApi;

/// <summary>
///     Access to the data of a tenant that is given for a limited time.  An application acts as itself, and states for
///     whom;
///     it only has to do with the scopes that it has registered.  Every change is processed directly rather than on the
///     bus,
///     whatever the consistency mode, so that whoever made it knows whether it succeeded.
/// </summary>
public static class TenantAccessEndpoints
{
    private static async Task<IResult> Get(Guid id, [FromQuery] bool? shouldIncludeInternal, ISessionContext sessionContext, IOptions<AccessOptions> accessOptions, ITenantAccessGrantQuery tenantAccessGrantQuery, CancellationToken cancellationToken)
    {
        var specification = new Query.TenantAccessGrant.Specification().AddId(id).IncludeInactive();

        if (!TryRestrict(specification, sessionContext, accessOptions.Value))
        {
            return Results.Forbid();
        }

        if (shouldIncludeInternal ?? false)
        {
            specification.IncludeInternal();
        }

        var grant = (await tenantAccessGrantQuery.SearchAsync(specification, cancellationToken)).SingleOrDefault();

        return grant != null ? Results.Ok(Map(grant)) : Results.NotFound();
    }

    private static bool HasSystemPermission(ISessionContext sessionContext, AccessOptions accessOptions, string permission)
    {
        return sessionContext.Session.HasPermission(accessOptions.SystemTenantId, permission);
    }

    private static Contracts.v1.TenantAccessGrant Map(Query.TenantAccessGrant grant)
    {
        return new()
        {
            Id = grant.Id,
            TenantId = grant.TenantId,
            TenantName = grant.TenantName,
            Type = (int)grant.Type,
            TypeName = grant.Type.ToString(),
            Status = (int)grant.Status,
            StatusName = grant.Status.ToString(),
            Application = grant.Application,
            TicketReference = grant.TicketReference,
            Reason = grant.Reason,
            Scopes = grant.Scopes,
            IsWriteAllowed = grant.IsWriteAllowed,
            DurationHours = grant.DurationHours,
            RequestedAt = grant.RequestedAt,
            RequestedBy = grant.RequestedBy,
            LapsesAt = grant.LapsesAt,
            GrantedAt = grant.GrantedAt,
            GrantedBy = grant.GrantedBy,
            ExpiresAt = grant.ExpiresAt,
            DeclinedAt = grant.DeclinedAt,
            DeclinedBy = grant.DeclinedBy,
            RevokedAt = grant.RevokedAt,
            RevokedBy = grant.RevokedBy,
            Category = (int?)grant.Category,
            CategoryName = grant.Category?.ToString(),
            IsUnapproved = grant.IsUnapproved,
            Internal = grant.Internal == null
                ? null
                : new()
                {
                    IsNotificationWithheld = grant.Internal.IsNotificationWithheld,
                    LegalBasis = grant.Internal.LegalBasis,
                    LegalBasisConfirmedBy = grant.Internal.LegalBasisConfirmedBy,
                    NotificationReleasedAt = grant.Internal.NotificationReleasedAt,
                    NotificationReleasedBy = grant.Internal.NotificationReleasedBy,
                    ReviewDueAt = grant.Internal.ReviewDueAt,
                    ReviewAlertedAt = grant.Internal.ReviewAlertedAt,
                    ReviewedAt = grant.Internal.ReviewedAt,
                    ReviewedBy = grant.Internal.ReviewedBy,
                    ReviewOutcome = (int?)grant.Internal.ReviewOutcome,
                    ReviewOutcomeName = grant.Internal.ReviewOutcome?.ToString(),
                    ReviewNotes = grant.Internal.ReviewNotes
                }
        };
    }

    private static TenantAccessDetails MapDetails(GrantTenantAccess message)
    {
        return new(message.TicketReference, message.Reason, message.Scopes, message.IsWriteAllowed, message.DurationHours);
    }

    public static WebApplication MapTenantAccessEndpoints(this WebApplication app, ApiVersionSet versionSet)
    {
        var apiVersion1 = new ApiVersion(1, 0);

        // the permissions are determined by the endpoints themselves, since there is more than one that is sufficient
        MapGrants("search", PostSearch).RequireSession();
        MapGrants("{id:Guid}/revoke", PostRevoke).RequireSession();

        app.MapGet("/v{version:apiVersion}/tenant-access-grants/{id:Guid}", Get)
            .WithTags("TenantAccess")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSession();

        MapGrants(string.Empty, Post).RequireSystemPermission(AccessPermissions.TenantAccessGrants.Delegate);
        MapGrants("request", PostRequest).RequireSystemPermission(AccessPermissions.TenantAccessGrants.Delegate);
        MapGrants("emergency", PostEmergency).RequireSystemPermission(AccessPermissions.TenantAccessGrants.Delegate);
        MapGrants("{id:Guid}/approve", PostApprove).RequireSystemPermission(AccessPermissions.TenantAccessGrants.Delegate);
        MapGrants("{id:Guid}/decline", PostDecline).RequireSystemPermission(AccessPermissions.TenantAccessGrants.Delegate);
        MapGrants("{id:Guid}/activate", PostActivate).RequireSystemPermission(AccessPermissions.TenantAccessGrants.Delegate);
        MapGrants("{id:Guid}/review", PostReview).RequireSystemPermission(AccessPermissions.TenantAccessGrants.Delegate);
        MapGrants("{id:Guid}/review-alert", PostReviewAlert).RequireSystemPermission(AccessPermissions.TenantAccessGrants.Delegate);
        MapGrants("{id:Guid}/release-notification", PostReleaseNotification).RequireSystemPermission(AccessPermissions.TenantAccessGrants.Delegate);

        app.MapPost("/v{version:apiVersion}/tenant-access-scopes", PostScopes)
            .WithTags("TenantAccess")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.TenantAccessGrants.Delegate);

        return app;

        RouteHandlerBuilder MapGrants(string path, Delegate handler)
        {
            return app.MapPost($"/v{{version:apiVersion}}/tenant-access-grants/{path}", handler)
                .WithTags("TenantAccess")
                .WithApiVersionSet(versionSet)
                .MapToApiVersion(apiVersion1);
        }
    }

    private static async Task<IResult> Post([FromBody] GrantTenantAccess message, ISessionContext sessionContext, IMediator mediator, CancellationToken cancellationToken)
    {
        var id = Guid.NewGuid();

        return await SendAsync(mediator, new Application.GrantTenantAccess(id, sessionContext.Session.IdentityId, message.IdentityId, message.TenantId, MapDetails(message), sessionContext.TenantId, sessionContext.Session.IdentityName), cancellationToken, () => new TenantAccessGrantIdentifier { Id = id });
    }

    private static async Task<IResult> PostActivate(Guid id, [FromBody] TenantAccessGrantDecision message, ISessionContext sessionContext, IMediator mediator, CancellationToken cancellationToken)
    {
        return await SendAsync(mediator, new ActivateEmergencyTenantAccess(id, sessionContext.Session.IdentityId, message.IdentityId ?? Guid.Empty, sessionContext.TenantId, sessionContext.Session.IdentityName), cancellationToken);
    }

    private static async Task<IResult> PostApprove(Guid id, [FromBody] ApproveTenantAccess message, ISessionContext sessionContext, IMediator mediator, CancellationToken cancellationToken)
    {
        return await SendAsync(mediator, new Application.ApproveTenantAccess(id, sessionContext.Session.IdentityId, message.IdentityId, message.Scopes, message.IsWriteAllowed, message.DurationHours, sessionContext.TenantId, sessionContext.Session.IdentityName), cancellationToken);
    }

    private static async Task<IResult> PostDecline(Guid id, [FromBody] TenantAccessGrantDecision message, ISessionContext sessionContext, IMediator mediator, CancellationToken cancellationToken)
    {
        return await SendAsync(mediator, new DeclineTenantAccess(id, sessionContext.Session.IdentityId, message.IdentityId ?? Guid.Empty, sessionContext.TenantId, sessionContext.Session.IdentityName), cancellationToken);
    }

    private static async Task<IResult> PostEmergency([FromBody] RequestEmergencyTenantAccess message, ISessionContext sessionContext, IMediator mediator, CancellationToken cancellationToken)
    {
        var id = Guid.NewGuid();

        return await SendAsync(mediator, new Application.RequestEmergencyTenantAccess(id, sessionContext.Session.IdentityId, message.IdentityId, message.TenantId, MapDetails(message), (EmergencyAccessCategory)message.Category, message.LegalBasis, message.LegalBasisConfirmedBy, sessionContext.TenantId, sessionContext.Session.IdentityName), cancellationToken, () => new TenantAccessGrantIdentifier { Id = id });
    }

    private static async Task<IResult> PostReleaseNotification(Guid id, [FromBody] TenantAccessGrantDecision message, ISessionContext sessionContext, IMediator mediator, CancellationToken cancellationToken)
    {
        return await SendAsync(mediator, new ReleaseTenantAccessNotification(id, sessionContext.Session.IdentityId, message.IdentityId ?? Guid.Empty, sessionContext.TenantId, sessionContext.Session.IdentityName), cancellationToken);
    }

    private static async Task<IResult> PostRequest([FromBody] RequestTenantAccess message, ISessionContext sessionContext, IMediator mediator, CancellationToken cancellationToken)
    {
        var id = Guid.NewGuid();

        return await SendAsync(mediator, new Application.RequestTenantAccess(id, sessionContext.Session.IdentityId, message.IdentityId, message.TenantId, MapDetails(message), sessionContext.TenantId, sessionContext.Session.IdentityName), cancellationToken, () => new TenantAccessGrantIdentifier { Id = id });
    }

    private static async Task<IResult> PostReview(Guid id, [FromBody] ReviewEmergencyTenantAccess message, ISessionContext sessionContext, IMediator mediator, CancellationToken cancellationToken)
    {
        return await SendAsync(mediator, new Application.ReviewEmergencyTenantAccess(id, sessionContext.Session.IdentityId, message.IdentityId, (EmergencyAccessReviewOutcome)message.Outcome, message.Notes, sessionContext.TenantId, sessionContext.Session.IdentityName), cancellationToken);
    }

    private static async Task<IResult> PostReviewAlert(Guid id, ISessionContext sessionContext, IMediator mediator, CancellationToken cancellationToken)
    {
        return await SendAsync(mediator, new RecordTenantAccessReviewAlert(id, sessionContext.Session.IdentityId, sessionContext.TenantId, sessionContext.Session.IdentityName), cancellationToken);
    }

    // An application revokes access on behalf of someone; someone with the permission to manage grants does so directly.
    private static async Task<IResult> PostRevoke(Guid id, [FromBody] TenantAccessGrantDecision message, ISessionContext sessionContext, IOptions<AccessOptions> accessOptions, IMediator mediator, CancellationToken cancellationToken)
    {
        var session = sessionContext.Session;

        if (!HasSystemPermission(sessionContext, accessOptions.Value, message.IdentityId.HasValue ? AccessPermissions.TenantAccessGrants.Delegate : AccessPermissions.TenantAccessGrants.Manage))
        {
            return Results.Forbid();
        }

        return await SendAsync(mediator, new RevokeTenantAccess(id, message.IdentityId.HasValue ? session.IdentityId : null, message.IdentityId ?? session.IdentityId, sessionContext.TenantId, session.IdentityName), cancellationToken);
    }

    private static async Task<IResult> PostScopes([FromBody] RegisterTenantAccessScopes message, ISessionContext sessionContext, IMediator mediator, CancellationToken cancellationToken)
    {
        return await SendAsync(mediator, new Application.RegisterTenantAccessScopes(sessionContext.Session.IdentityId, message.Scopes.Select(item => new TenantAccessScopeRegistration(item.Name, item.Description, item.IsWriteAvailable)).ToList(), sessionContext.TenantId, sessionContext.Session.IdentityName), cancellationToken);
    }

    private static async Task<IResult> PostSearch([FromBody] Contracts.v1.TenantAccessGrant.Specification specification, ISessionContext sessionContext, IOptions<AccessOptions> accessOptions, ITenantAccessGrantQuery tenantAccessGrantQuery, CancellationToken cancellationToken)
    {
        var search = new Query.TenantAccessGrant.Specification().WithMaximumRows(specification.MaximumRows);

        if (!TryRestrict(search, sessionContext, accessOptions.Value))
        {
            return Results.Forbid();
        }

        // an empty id is more likely to be a mistake than a search for every tenant
        if (specification.TenantId == Guid.Empty)
        {
            return Results.BadRequest("The id of the tenant may not be empty.");
        }

        if (specification.TenantId.HasValue)
        {
            search.WithTenantId(specification.TenantId.Value);
        }

        if (!string.IsNullOrWhiteSpace(specification.Application))
        {
            search.WithApplication(specification.Application);
        }

        if (specification.ShouldIncludeInactive)
        {
            search.IncludeInactive();
        }

        if (specification.ShouldIncludeInternal)
        {
            search.IncludeInternal();
        }

        if (specification.IsOutstanding)
        {
            search.WithOutstanding();
        }

        return Results.Ok((await tenantAccessGrantQuery.SearchAsync(search, cancellationToken)).Select(Map).ToList());
    }

    internal static async Task<IResult> SendAsync(IMediator mediator, object message, CancellationToken cancellationToken, Func<object>? getContent = null)
    {
        try
        {
            await mediator.SendAsync(message, cancellationToken);

            return getContent != null ? Results.Ok(getContent()) : Results.Ok();
        }
        catch (ArgumentException ex)
        {
            return Results.BadRequest(ex.Message);
        }
        catch (DomainException ex)
        {
            return Results.Conflict(ex.Message);
        }
        catch (TenantAccessNotFoundException)
        {
            return Results.NotFound();
        }
        catch (TenantAccessRefusedException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status403Forbidden);
        }
    }

    // Someone who may view the grants and the log sees those of every application, and an application only its own.
    internal static bool TryGetApplicationIdentityId(ISessionContext sessionContext, AccessOptions accessOptions, out Guid? applicationIdentityId)
    {
        applicationIdentityId = null;

        if (HasSystemPermission(sessionContext, accessOptions, AccessPermissions.TenantAccessGrants.View))
        {
            return true;
        }

        if (!HasSystemPermission(sessionContext, accessOptions, AccessPermissions.TenantAccessGrants.Delegate))
        {
            return false;
        }

        applicationIdentityId = sessionContext.Session.IdentityId;

        return true;
    }

    private static bool TryRestrict(Query.TenantAccessGrant.Specification specification, ISessionContext sessionContext, AccessOptions accessOptions)
    {
        if (!TryGetApplicationIdentityId(sessionContext, accessOptions, out var applicationIdentityId))
        {
            return false;
        }

        if (applicationIdentityId.HasValue)
        {
            specification.WithApplicationIdentityId(applicationIdentityId.Value);
        }

        return true;
    }
}