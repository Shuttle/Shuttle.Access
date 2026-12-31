using Asp.Versioning;
using Asp.Versioning.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Shuttle.Access.Application;
using Shuttle.Access.AspNetCore;
using Shuttle.Access.Query;
using Shuttle.Access.WebApi.Contracts.v1;
using Shuttle.Mediator;

namespace Shuttle.Access.WebApi;

/// <summary>
///     The subscriptions of other applications to the events of Shuttle.Access.
/// </summary>
public static class SubscriptionEndpoints
{
    private static async Task<IResult> Delete(Guid id, ISessionContext sessionContext, IOptions<AccessOptions> accessOptions, IEventSubscriptionRepository eventSubscriptionRepository, CancellationToken cancellationToken)
    {
        if (!TryGetIdentityId(sessionContext, accessOptions.Value, AccessPermissions.Subscriptions.Manage, out var identityId))
        {
            return Results.Forbid();
        }

        return await eventSubscriptionRepository.RemoveAsync(id, identityId, cancellationToken)
            ? Results.Ok()
            : Results.NotFound();
    }

    private static Subscription Map(EventSubscription subscription)
    {
        return new()
        {
            Id = subscription.Id,
            IdentityId = subscription.IdentityId,
            IdentityName = subscription.IdentityName,
            MessageType = subscription.MessageType,
            InboxWorkTransportUri = subscription.InboxWorkTransportUri,
            RegisteredAt = subscription.RegisteredAt
        };
    }

    public static WebApplication MapSubscriptionEndpoints(this WebApplication app, ApiVersionSet versionSet)
    {
        var apiVersion1 = new ApiVersion(1, 0);

        app.MapPost("/v{version:apiVersion}/subscriptions", Post)
            .WithTags("Subscriptions")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireAnySystemPermission(AccessPermissions.Subscriptions.Register, AccessPermissions.Subscriptions.Manage);

        // the permission is determined by the endpoint itself for these, since there is more than one that is sufficient
        app.MapPost("/v{version:apiVersion}/subscriptions/search", PostSearch)
            .WithTags("Subscriptions")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSession();

        app.MapDelete("/v{version:apiVersion}/subscriptions/{id:Guid}", Delete)
            .WithTags("Subscriptions")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSession();

        return app;
    }

    private static async Task<IResult> Post([FromBody] RegisterSubscriptions message, ISessionContext sessionContext, IMediator mediator, CancellationToken cancellationToken)
    {
        return await TenantAccessEndpoints.SendAsync(mediator, new RegisterEventSubscriptions(sessionContext.Session.IdentityId, message.InboxWorkTransportUri, message.MessageTypes ?? []), cancellationToken);
    }

    private static async Task<IResult> PostSearch([FromBody] Subscription.Specification specification, ISessionContext sessionContext, IOptions<AccessOptions> accessOptions, IEventSubscriptionQuery eventSubscriptionQuery, CancellationToken cancellationToken)
    {
        if (!TryGetIdentityId(sessionContext, accessOptions.Value, AccessPermissions.Subscriptions.View, out var identityId))
        {
            return Results.Forbid();
        }

        // an empty id is more likely to be a mistake than a search for everything
        if (specification.IdentityId == Guid.Empty)
        {
            return Results.BadRequest("The id may not be empty.");
        }

        if (identityId.HasValue && specification.IdentityId.HasValue && specification.IdentityId != identityId)
        {
            return Results.Forbid();
        }

        var search = new EventSubscription.Specification();

        if ((identityId ?? specification.IdentityId) is { } id)
        {
            search.WithIdentityId(id);
        }

        if (!string.IsNullOrWhiteSpace(specification.MessageType))
        {
            search.WithMessageType(specification.MessageType);
        }

        return Results.Ok((await eventSubscriptionQuery.SearchAsync(search, cancellationToken)).Select(Map).ToList());
    }

    /// <summary>
    ///     Without the given permission, an identity that may register subscriptions is limited to its own.
    /// </summary>
    private static bool TryGetIdentityId(ISessionContext sessionContext, AccessOptions accessOptions, string permission, out Guid? identityId)
    {
        identityId = null;

        if (sessionContext.Session.HasPermission(accessOptions.SystemTenantId, permission))
        {
            return true;
        }

        if (!sessionContext.Session.HasPermission(accessOptions.SystemTenantId, AccessPermissions.Subscriptions.Register))
        {
            return false;
        }

        identityId = sessionContext.Session.IdentityId;

        return true;
    }
}