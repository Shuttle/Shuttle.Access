using Asp.Versioning;
using Asp.Versioning.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Shuttle.Access.Application;
using Shuttle.Access.AspNetCore;
using Shuttle.Mediator;

namespace Shuttle.Access.WebApi;

/// <summary>
///     Decides on access to the data of a tenant, and keeps the log of it.  There is no endpoint to change or delete an entry.
/// </summary>
public static class TenantAccessLogEndpoints
{
    private static Contracts.v1.TenantAccessLog Map(Query.TenantAccessLog entry)
    {
        return new()
        {
            Id = entry.Id,
            AccessedAt = entry.AccessedAt,
            TenantId = entry.TenantId,
            TenantName = entry.TenantName,
            Application = entry.Application,
            TenantAccessGrantId = entry.TenantAccessGrantId,
            TicketReference = entry.TicketReference,
            IdentityId = entry.IdentityId,
            IdentityName = entry.IdentityName,
            Operation = entry.Operation,
            Scope = entry.Scope,
            IsWrite = entry.IsWrite,
            Outcome = (int)entry.Outcome,
            OutcomeName = entry.Outcome.ToString(),
            FilterNames = entry.FilterNames,
            RecordIds = entry.RecordIds,
            RecordCount = entry.RecordCount
        };
    }

    public static WebApplication MapTenantAccessLogEndpoints(this WebApplication app, ApiVersionSet versionSet)
    {
        var apiVersion1 = new ApiVersion(1, 0);

        app.MapPost("/v{version:apiVersion}/tenant-access/authorize", PostAuthorize)
            .WithTags("TenantAccess")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.TenantAccessGrants.Delegate);

        app.MapPost("/v{version:apiVersion}/tenant-access/{logId:Guid}/records", PostRecords)
            .WithTags("TenantAccess")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.TenantAccessGrants.Delegate);

        // the permission is determined by the endpoint itself, since there is more than one that is sufficient
        app.MapPost("/v{version:apiVersion}/tenant-access-log/search", PostSearch)
            .WithTags("TenantAccess")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSession();

        return app;
    }

    private static async Task<IResult> PostAuthorize([FromBody] Contracts.v1.AuthorizeTenantAccess message, ISessionContext sessionContext, IMediator mediator, CancellationToken cancellationToken)
    {
        var authorize = new AuthorizeTenantAccess(sessionContext.Session.IdentityId, message.IdentityId, message.TenantId, message.Application, message.Operation, (TenantAccessType)message.Access)
        {
            Scope = message.Scope,
            IsGrantRequired = message.IsGrantRequired,
            IsLogOnly = message.IsLogOnly,
            FilterNames = message.FilterNames ?? []
        };

        return await TenantAccessEndpoints.SendAsync(mediator, authorize, cancellationToken, () =>
        {
            var decision = authorize.Decision ?? throw new InvalidOperationException("The access has not been decided on.");

            return new Contracts.v1.TenantAccessDecision
            {
                LogId = decision.LogId,
                IsAllowed = decision.IsAllowed,
                Outcome = (int)decision.Outcome,
                OutcomeName = decision.Outcome.ToString(),
                TenantAccessGrantId = decision.TenantAccessGrantId
            };
        });
    }

    private static async Task<IResult> PostRecords(Guid logId, [FromBody] Contracts.v1.AddTenantAccessRecords message, ISessionContext sessionContext, IMediator mediator, CancellationToken cancellationToken)
    {
        return await TenantAccessEndpoints.SendAsync(mediator, new AddTenantAccessRecords(logId, sessionContext.Session.IdentityId, message.RecordIds), cancellationToken);
    }

    private static async Task<IResult> PostSearch([FromBody] Contracts.v1.TenantAccessLog.Specification specification, ISessionContext sessionContext, IOptions<AccessOptions> accessOptions, ITenantAccessLogQuery tenantAccessLogQuery, CancellationToken cancellationToken)
    {
        if (!TenantAccessEndpoints.TryGetApplicationIdentityId(sessionContext, accessOptions.Value, out var applicationIdentityId))
        {
            return Results.Forbid();
        }

        // an empty id is more likely to be a mistake than a search for everything
        if (specification.TenantId == Guid.Empty || specification.TenantAccessGrantId == Guid.Empty || specification.IdentityId == Guid.Empty)
        {
            return Results.BadRequest("The ids may not be empty.");
        }

        if (specification.Outcome.HasValue && !Enum.IsDefined((TenantAccessOutcome)specification.Outcome.Value))
        {
            return Results.BadRequest("The outcome is not valid.");
        }

        if (specification.AccessedAtFromInclusive >= specification.AccessedAtToExclusive)
        {
            return Results.BadRequest($"'{nameof(specification.AccessedAtFromInclusive)}' must be earlier than '{nameof(specification.AccessedAtToExclusive)}'.");
        }

        var search = new Query.TenantAccessLog.Specification().WithPage(specification.PageNumber, specification.PageSize);

        if (applicationIdentityId.HasValue)
        {
            search.WithApplicationIdentityId(applicationIdentityId.Value);
        }

        if (specification.TenantId.HasValue)
        {
            search.WithTenantId(specification.TenantId.Value);
        }

        if (!string.IsNullOrWhiteSpace(specification.Application))
        {
            search.WithApplication(specification.Application);
        }

        if (specification.TenantAccessGrantId.HasValue)
        {
            search.WithTenantAccessGrantId(specification.TenantAccessGrantId.Value);
        }

        if (specification.IdentityId.HasValue)
        {
            search.WithIdentityId(specification.IdentityId.Value);
        }

        if (specification.Outcome.HasValue)
        {
            search.WithOutcome((TenantAccessOutcome)specification.Outcome.Value);
        }

        if (specification.AccessedAtFromInclusive.HasValue)
        {
            search.WithAccessedAtFromInclusive(specification.AccessedAtFromInclusive.Value);
        }

        if (specification.AccessedAtToExclusive.HasValue)
        {
            search.WithAccessedAtToExclusive(specification.AccessedAtToExclusive.Value);
        }

        if (specification.ShouldIncludeInternal)
        {
            search.IncludeInternal();
        }

        return Results.Ok((await tenantAccessLogQuery.SearchAsync(search, cancellationToken)).Select(Map).ToList());
    }
}
