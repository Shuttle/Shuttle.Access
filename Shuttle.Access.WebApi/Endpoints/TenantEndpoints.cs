using Asp.Versioning;
using Asp.Versioning.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Shuttle.Access.AspNetCore;
using Shuttle.Access.Messages.v1;
using Shuttle.Access.WebApi.Contracts.v1;
using RegisterTenant = Shuttle.Access.WebApi.Contracts.v1.RegisterTenant;

namespace Shuttle.Access.WebApi;

public static class TenantEndpoints
{
    private static async Task<IResult> Delete(Guid id, ISessionContext sessionContext, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new RemoveTenant { Id = id }),
            () => new Application.RemoveTenant(id, sessionContext.TenantId, sessionContext.Session.IdentityName),
            cancellationToken);

        return Results.Accepted();
    }

    // Only a caller operating in the system tenant sees every tenant; any other caller only sees the tenant it is
    // currently operating in.
    private static async Task<IResult> Get(Guid id, ISessionContext sessionContext, IOptions<AccessOptions> accessOptions, ITenantQuery tenantQuery, CancellationToken cancellationToken)
    {
        if (!sessionContext.TenantId.Equals(accessOptions.Value.SystemTenantId) && !sessionContext.TenantId.Equals(id))
        {
            return Results.BadRequest();
        }

        var specification = new Query.Tenant.Specification().AddId(id);

        var tenant = (await tenantQuery.SearchAsync(specification, cancellationToken)).SingleOrDefault();

        return tenant != null
            ? Results.Ok(Map(tenant))
            : Results.BadRequest();
    }

    private static Contracts.v1.Tenant Map(Query.Tenant tenant)
    {
        return new()
        {
            Id = tenant.Id,
            Name = tenant.Name,
            Status = (int)tenant.Status,
            StatusName = tenant.Status.ToString()
        };
    }

    public static WebApplication MapTenantEndpoints(this WebApplication app, ApiVersionSet versionSet)
    {
        var apiVersion1 = new ApiVersion(1, 0);

        app.MapPost("/v{version:apiVersion}/tenants/search", Search)
            .WithTags("Tenants")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequirePermission(AccessPermissions.Tenants.View);

        app.MapGet("/v{version:apiVersion}/tenants/{id:Guid}", Get)
            .WithTags("Tenants")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequirePermission(AccessPermissions.Tenants.View);

        app.MapDelete("/v{version:apiVersion}/tenants/{id:Guid}", Delete)
            .WithTags("Roles")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Tenants.Manage);

        app.MapPost("/v{version:apiVersion}/tenants/", Post)
            .WithTags("Tenants")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireAnySystemPermission(AccessPermissions.Tenants.Register, AccessPermissions.Tenants.Manage);

        app.MapPatch("/v{version:apiVersion}/tenants/{id:Guid}/status", PatchStatus)
            .WithTags("Tenants")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Tenants.Manage);

        return app;
    }

    private static async Task<IResult> PatchStatus(Guid id, [FromBody] SetStatus message, ISessionContext sessionContext, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined((TenantStatus)message.Status))
        {
            return Results.BadRequest($"The tenant status '{message.Status}' is invalid.");
        }

        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new SetTenantStatus
            {
                Id = id,
                Status = message.Status
            }),
            () => new Application.SetTenantStatus(id, (TenantStatus)message.Status, sessionContext.TenantId, sessionContext.Session.IdentityName),
            cancellationToken);

        return Results.Accepted();
    }

    private static async Task<IResult> Post([FromBody] RegisterTenant message, ISessionContext sessionContext, IIdentityQuery identityQuery, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined((TenantStatus)message.Status))
        {
            return Results.BadRequest($"The tenant status '{message.Status}' is invalid.");
        }

        if (await identityQuery.CountAsync(new Query.Identity.Specification().WithName(message.AdministratorIdentityName), cancellationToken) == 0)
        {
            return Results.BadRequest($"Could not find an identity with name '{message.AdministratorIdentityName}'.");
        }

        var tenantId = message.Id ?? Guid.NewGuid();
        var accessAdministratorRoleId = Guid.NewGuid();

        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new Messages.v1.RegisterTenant
            {
                Id = tenantId,
                Name = message.Name,
                Status = message.Status,
                AdministratorIdentityName = message.AdministratorIdentityName,
                AccessAdministratorRoleId = accessAdministratorRoleId
            }),
            () => new Application.RegisterTenant(tenantId, message.Name, (TenantStatus)message.Status, sessionContext.TenantId, sessionContext.Session.IdentityName)
            {
                AdministratorIdentityName = message.AdministratorIdentityName,
                AccessAdministratorRoleId = accessAdministratorRoleId
            },
            cancellationToken);

        return Results.Accepted();
    }

    private static async Task<IResult> Search([FromBody] Contracts.v1.Tenant.Specification specification, ISessionContext sessionContext, IOptions<AccessOptions> accessOptions, ITenantQuery tenantQuery, CancellationToken cancellationToken)
    {
        var search = new Query.Tenant.Specification();

        if (!string.IsNullOrWhiteSpace(specification.NameMatch))
        {
            search.WithNameMatch(specification.NameMatch);
        }

        if (!sessionContext.TenantId.Equals(accessOptions.Value.SystemTenantId))
        {
            search.AddId(sessionContext.TenantId);
        }

        return Results.Ok((await tenantQuery.SearchAsync(search, cancellationToken)).Select(Map).ToList());
    }
}