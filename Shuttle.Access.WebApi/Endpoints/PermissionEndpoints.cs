using System.Text;
using System.Text.Json;
using Asp.Versioning;
using Asp.Versioning.Builder;
using Microsoft.AspNetCore.Mvc;
using Shuttle.Access.AspNetCore;
using Shuttle.Access.Messages.v1;
using Shuttle.Access.WebApi.Contracts.v1;
using RegisterPermission = Shuttle.Access.WebApi.Contracts.v1.RegisterPermission;

namespace Shuttle.Access.WebApi;

public static class PermissionEndpoints
{
    private static async Task<IResult> Get(Guid id, IPermissionQuery permissionQuery)
    {
        var permission = (await permissionQuery.SearchAsync(new Query.Permission.Specification().AddId(id))).SingleOrDefault();
        return permission != null ? Results.Ok(Map(permission)) : Results.BadRequest();
    }

    private static Contracts.v1.Permission Map(Query.Permission permission)
    {
        return new()
        {
            Id = permission.Id,
            Name = permission.Name,
            Description = permission.Description,
            Status = (int)permission.Status,
            StatusName = permission.Status.ToString()
        };
    }

    public static WebApplication MapPermissionEndpoints(this WebApplication app, ApiVersionSet versionSet)
    {
        var apiVersion1 = new ApiVersion(1, 0);

        app.MapPost("/v{version:apiVersion}/permissions/search", PostSearch)
            .WithTags("Permissions")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSession();

        app.MapGet("/v{version:apiVersion}/permissions/{id:Guid}", Get)
            .WithTags("Permissions")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSession();

        app.MapPost("/v{version:apiVersion}/permissions", Post)
            .WithTags("Permissions")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireAnySystemPermission(AccessPermissions.Permissions.Register, AccessPermissions.Permissions.Manage);

        app.MapPost("/v{version:apiVersion}/permissions/file", PostFile)
            .WithTags("Permissions")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireAnySystemPermission(AccessPermissions.Permissions.Register, AccessPermissions.Permissions.Manage);

        app.MapPost("/v{version:apiVersion}/permissions/upload", PostUpload)
            .WithTags("Permissions")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireAnySystemPermission(AccessPermissions.Permissions.Register, AccessPermissions.Permissions.Manage);

        app.MapPost("/v{version:apiVersion}/permissions/download", PostDownload)
            .WithTags("Permissions")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequirePermission(AccessPermissions.Permissions.View);

        app.MapPatch("/v{version:apiVersion}/permissions/{id:Guid}/name", PatchName)
            .WithTags("Permissions")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Permissions.Manage);

        app.MapPatch("/v{version:apiVersion}/permissions/{id:Guid}/description", PatchDescription)
            .WithTags("Permissions")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Permissions.Manage);

        app.MapPatch("/v{version:apiVersion}/permissions/{id:Guid}/status", PatchStatus)
            .WithTags("Permissions")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Permissions.Manage);

        return app;
    }

    private static int? FindInvalidStatus(params IEnumerable<int> statuses)
    {
        return statuses.Where(status => !Enum.IsDefined((PermissionStatus)status)).Select(status => (int?)status).FirstOrDefault();
    }

    private static async Task<IResult> PatchDescription(Guid id, [FromBody] SetDescription message, ISessionContext sessionContext, MessageDispatcher messageDispatcher)
    {
        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new SetPermissionDescription
            {
                Id = id,
                Description = message.Description
            }),
            () => new Application.SetPermissionDescription(id, message.Description, sessionContext.TenantId, sessionContext.Session.IdentityName));

        return Results.Accepted();
    }

    private static async Task<IResult> PatchName(Guid id, SetName message, ISessionContext sessionContext, MessageDispatcher messageDispatcher)
    {
        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new SetPermissionName
            {
                Id = id,
                Name = message.Name
            }),
            () => new Application.SetPermissionName(id, message.Name, sessionContext.TenantId, sessionContext.Session.IdentityName));

        return Results.Accepted();
    }

    private static async Task<IResult> PatchStatus(Guid id, SetStatus message, ISessionContext sessionContext, MessageDispatcher messageDispatcher)
    {
        if (FindInvalidStatus(message.Status) is { } status)
        {
            return Results.BadRequest($"The permission status '{status}' is invalid.");
        }

        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new SetPermissionStatus
            {
                Id = id,
                Status = message.Status
            }),
            () => new Application.SetPermissionStatus(id, (PermissionStatus)message.Status, sessionContext.TenantId, sessionContext.Session.IdentityName));

        return Results.Accepted();
    }

    private static async Task<IResult> Post(RegisterPermission message, ISessionContext sessionContext, MessageDispatcher messageDispatcher)
    {
        if (FindInvalidStatus(message.Status) is { } status)
        {
            return Results.BadRequest($"The permission status '{status}' is invalid.");
        }

        var id = message.Id ?? Guid.NewGuid();

        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new Messages.v1.RegisterPermission
            {
                Id = id,
                Name = message.Name,
                Description = message.Description,
                Status = message.Status
            }),
            () => new Application.RegisterPermission(id, message.Name, message.Description, (PermissionStatus)message.Status, sessionContext.TenantId, sessionContext.Session.IdentityName));

        return Results.Accepted();
    }

    private static async Task<IResult> PostDownload(List<Guid> ids, IPermissionQuery permissionQuery)
    {
        if (ids.Count == 0)
        {
            return Results.BadRequest();
        }

        var permissions = (await permissionQuery.SearchAsync(new Query.Permission.Specification().AddIds(ids))).Select(item => new RegisterPermission
            {
                Id = item.Id,
                Name = item.Name,
                Description = item.Description,
                Status = (int)item.Status
            })
            .ToList();

        return Results.File(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(permissions)), "application/json", "permissions.json");
    }

    private static async Task<IResult> PostFile(ISessionContext sessionContext, HttpContext httpContext, MessageDispatcher messageDispatcher)
    {
        var form = httpContext.Request.Form;

        if (form.Files.Count == 0)
        {
            return Results.BadRequest();
        }

        var registerPermissions = JsonSerializer.Deserialize<List<RegisterPermission>>(form.Files[0].OpenReadStream(), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        if (registerPermissions == null || !registerPermissions.Any())
        {
            return Results.BadRequest();
        }

        if (FindInvalidStatus(registerPermissions.Select(item => item.Status)) is { } status)
        {
            return Results.BadRequest($"The permission status '{status}' is invalid.");
        }

        foreach (var registerPermission in registerPermissions)
        {
            var id = registerPermission.Id ?? Guid.NewGuid();

            await messageDispatcher.DispatchAsync(
                () => sessionContext.Audit(new Messages.v1.RegisterPermission
                {
                    Id = id,
                    Name = registerPermission.Name,
                    Description = registerPermission.Description,
                    Status = registerPermission.Status
                }),
                () => new Application.RegisterPermission(id, registerPermission.Name, registerPermission.Description, (PermissionStatus)registerPermission.Status, sessionContext.TenantId, sessionContext.Session.IdentityName));
        }

        return Results.Accepted();
    }

    private static async Task<IResult> PostSearch(IPermissionQuery permissionQuery, [FromBody] Contracts.v1.Permission.Specification specification)
    {
        var search = new Query.Permission.Specification();

        if (!string.IsNullOrWhiteSpace(specification.NameMatch))
        {
            search.WithNameMatch(specification.NameMatch);
        }

        search.AddIds(specification.Ids);

        return Results.Ok((await permissionQuery.SearchAsync(search)).Select(Map).ToList());
    }

    private static async Task<IResult> PostUpload(List<RegisterPermission> registerPermissions, ISessionContext sessionContext, MessageDispatcher messageDispatcher)
    {
        if (!registerPermissions.Any())
        {
            return Results.BadRequest();
        }

        if (FindInvalidStatus(registerPermissions.Select(item => item.Status)) is { } status)
        {
            return Results.BadRequest($"The permission status '{status}' is invalid.");
        }

        foreach (var registerPermission in registerPermissions)
        {
            var id = registerPermission.Id ?? Guid.NewGuid();

            await messageDispatcher.DispatchAsync(
                () => sessionContext.Audit(new Messages.v1.RegisterPermission
                {
                    Id = id,
                    Name = registerPermission.Name,
                    Description = registerPermission.Description,
                    Status = registerPermission.Status
                }),
                () => new Application.RegisterPermission(id, registerPermission.Name, registerPermission.Description, (PermissionStatus)registerPermission.Status, sessionContext.TenantId, sessionContext.Session.IdentityName));
        }

        return Results.Accepted();
    }
}