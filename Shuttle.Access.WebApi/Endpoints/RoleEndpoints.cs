using System.Text;
using System.Text.Json;
using Asp.Versioning;
using Asp.Versioning.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Shuttle.Access.AspNetCore;
using Shuttle.Access.Messages.v1;
using Shuttle.Access.Query;
using Shuttle.Access.WebApi.Contracts.v1;
using RegisterPermission = Shuttle.Access.Messages.v1.RegisterPermission;
using RegisterRole = Shuttle.Access.WebApi.Contracts.v1.RegisterRole;

namespace Shuttle.Access.WebApi;

public static class RoleEndpoints
{
    // Changing a role that belongs to a tenant other than the one the caller is currently operating in is a cross-tenant
    // action restricted to callers operating in the system tenant.
    private static async Task<bool> CanChangeAsync(Guid id, ISessionContext sessionContext, AccessOptions accessOptions, IRoleQuery roleQuery, CancellationToken cancellationToken)
    {
        if (sessionContext.TenantId.Equals(accessOptions.SystemTenantId))
        {
            return true;
        }

        var role = await roleQuery.FindAsync(new Query.Role.Specification().AddId(id), cancellationToken);

        return role != null && role.TenantId.Equals(sessionContext.TenantId);
    }

    private static async Task<IResult> Delete(Guid id, ISessionContext sessionContext, [FromServices] IOptions<AccessOptions> accessOptions, [FromServices] IRoleQuery roleQuery, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        if (!await CanChangeAsync(id, sessionContext, accessOptions.Value, roleQuery, cancellationToken))
        {
            return Results.Forbid();
        }

        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new RemoveRole { Id = id }),
            () => new Application.RemoveRole(id, sessionContext.TenantId, sessionContext.Session.IdentityName), cancellationToken);

        return Results.Accepted();
    }

    // Reading a role that belongs to a tenant other than the one the caller is currently operating in is also restricted to
    // callers operating in the system tenant.
    private static Query.Role.Specification GetReadSpecification(ISessionContext sessionContext, AccessOptions accessOptions)
    {
        var specification = new Query.Role.Specification();

        return sessionContext.TenantId.Equals(accessOptions.SystemTenantId) ? specification : specification.WithTenantId(sessionContext.TenantId);
    }

    private static async Task<IResult> Get(Guid id, ISessionContext sessionContext, [FromServices] IOptions<AccessOptions> accessOptions, [FromServices] IRoleQuery roleQuery, CancellationToken cancellationToken)
    {
        var specification = GetReadSpecification(sessionContext, accessOptions.Value).AddId(id);

        var role = (await roleQuery.SearchAsync(specification.IncludePermissions(), cancellationToken)).FirstOrDefault();

        return role != null
            ? Results.Ok(Map(role))
            : Results.BadRequest();
    }

    private static Contracts.v1.Role Map(Query.Role role)
    {
        return new()
        {
            Id = role.Id,
            Name = role.Name,
            TenantId = role.TenantId,
            TenantName = role.TenantName,
            Permissions = role.Permissions.Select(item => new Contracts.v1.Permission
            {
                Id = item.Id,
                Name = item.Name,
                Description = item.Description,
                Status = (int)item.Status
            }).ToList(),
            Identities = role.Identities.Select(item => new Contracts.v1.Role.Identity
            {
                Id = item.Id,
                Name = item.Name,
                Description = item.Description
            }).ToList()
        };
    }

    public static WebApplication MapRoleEndpoints(this WebApplication app, ApiVersionSet versionSet)
    {
        var apiVersion1 = new ApiVersion(1, 0);

        app.MapPatch("/v{version:apiVersion}/roles/{id:Guid}/name", PatchName)
            .WithTags("Roles")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequirePermission(AccessPermissions.Roles.Manage);

        app.MapPatch("/v{version:apiVersion}/roles/{id:Guid}/permissions/{permissionId:Guid}/status", PatchPermissionStatus)
            .WithTags("Roles")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequirePermission(AccessPermissions.Roles.Manage);

        app.MapPost("/v{version:apiVersion}/roles/{id:Guid}/permissions/availability", PostPermissionsAvailability)
            .WithTags("Roles")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequirePermission(AccessPermissions.Roles.Manage);

        app.MapPost("/v{version:apiVersion}/roles/search", PostSearch)
            .WithTags("Roles")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequirePermission(AccessPermissions.Roles.View);

        app.MapGet("/v{version:apiVersion}/roles/{id:Guid}", Get)
            .WithTags("Roles")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequirePermission(AccessPermissions.Roles.View);

        app.MapDelete("/v{version:apiVersion}/roles/{id:Guid}", Delete)
            .WithTags("Roles")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequirePermission(AccessPermissions.Roles.Remove);

        app.MapPost("/v{version:apiVersion}/roles", Post)
            .WithTags("Roles")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1);

        app.MapPost("/v{version:apiVersion}/roles/file", PostFile)
            .WithTags("Permissions")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireAnyPermission(AccessPermissions.Roles.Register, AccessPermissions.Roles.Manage);

        app.MapPost("/v{version:apiVersion}/roles/upload", PostUpload)
            .WithTags("Roles")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireAnyPermission(AccessPermissions.Roles.Register, AccessPermissions.Roles.Manage);

        app.MapPost("/v{version:apiVersion}/roles/download", PostDownload)
            .WithTags("Permissions")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequirePermission(AccessPermissions.Roles.View);

        return app;
    }

    private static async Task<IResult> PatchName(Guid id, [FromBody] SetName message, ISessionContext sessionContext, [FromServices] IOptions<AccessOptions> accessOptions, [FromServices] IRoleQuery roleQuery, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        if (!await CanChangeAsync(id, sessionContext, accessOptions.Value, roleQuery, cancellationToken))
        {
            return Results.Forbid();
        }

        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new SetRoleName
            {
                Id = id,
                Name = message.Name
            }),
            () => new Application.SetRoleName(id, message.Name, sessionContext.TenantId, sessionContext.Session.IdentityName), cancellationToken);

        return Results.Accepted();
    }

    private static async Task<IResult> PatchPermissionStatus(Guid id, Guid permissionId, [FromBody] SetActiveStatus message, ISessionContext sessionContext, [FromServices] IOptions<AccessOptions> accessOptions, [FromServices] IRoleQuery roleQuery, [FromServices] IPermissionQuery permissionQuery, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        if (!await CanChangeAsync(id, sessionContext, accessOptions.Value, roleQuery, cancellationToken))
        {
            return Results.Forbid();
        }

        // A permission may only be added to a role once it has been registered (and projected); otherwise the event
        // would be accepted but the role projection would defer it indefinitely, stalling every subsequent role event.
        if (message.Active && !await permissionQuery.ContainsAsync(new Query.Permission.Specification().AddId(permissionId), cancellationToken))
        {
            return Results.BadRequest($"Could not find a permission with id '{permissionId}'.");
        }

        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new SetRolePermissionStatus
            {
                RoleId = id,
                PermissionId = permissionId,
                Active = message.Active
            }),
            () => new Application.SetRolePermissionStatus(id, permissionId, message.Active, sessionContext.TenantId, sessionContext.Session.IdentityName), cancellationToken);

        return Results.Accepted();
    }

    private static async Task<IResult> Post(RegisterRole message, ISessionContext sessionContext, [FromServices] IOptions<AccessOptions> accessOptions, [FromServices] ITenantQuery tenantQuery, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        if (!sessionContext.IsAuthorized)
        {
            return Results.Unauthorized();
        }

        if (Guid.Empty.Equals(message.TenantId))
        {
            message.TenantId = sessionContext.TenantId;
        }

        // Registering a role for the tenant that the caller is currently operating in only requires the permission to register
        // or manage roles.  Any other tenant is a cross-tenant action that is restricted to callers that may manage that tenant,
        // or that are operating in the system tenant and may manage tenants there.
        var systemTenantId = accessOptions.Value.SystemTenantId;
        var canRegister = message.TenantId.Equals(sessionContext.TenantId) && sessionContext.HasAnyPermission(AccessPermissions.Roles.Register, AccessPermissions.Roles.Manage);
        var canManageTenant = sessionContext.Session.HasPermission(message.TenantId, AccessPermissions.Tenants.Manage) ||
                              (sessionContext.TenantId.Equals(systemTenantId) && sessionContext.Session.HasPermission(systemTenantId, AccessPermissions.Tenants.Manage));

        if (!canRegister && !canManageTenant)
        {
            return Results.Forbid();
        }

        // A role may only be registered for a tenant that has been registered (and projected); otherwise the
        // registration would be accepted but its event could never be projected, stalling the role projection.
        if (await tenantQuery.CountAsync(new Query.Tenant.Specification().AddId(message.TenantId), cancellationToken) == 0)
        {
            return Results.BadRequest($"Could not find a tenant with id '{message.TenantId}'.");
        }

        var roleId = message.Id ?? Guid.NewGuid();

        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new Messages.v1.RegisterRole
            {
                Id = roleId,
                Name = message.Name,
                TenantId = message.TenantId,
                Permissions = message.Permissions.Select(item => new RegisterPermission
                {
                    Id = item.Id ?? Guid.NewGuid(),
                    Name = item.Name,
                    Description = item.Description,
                    Status = item.Status
                }).ToList()
            }),
            () =>
            {
                var registerRoleParticipantMessage = new Application.RegisterRole(roleId, message.TenantId, message.Name, sessionContext.TenantId, sessionContext.Session.IdentityName);

                foreach (var permission in message.Permissions)
                {
                    registerRoleParticipantMessage.AddPermissionName(permission.Name);
                }

                return registerRoleParticipantMessage;
            }, cancellationToken);

        return Results.Accepted();
    }

    private static async Task<IResult> PostDownload(List<Guid> ids, ISessionContext sessionContext, [FromServices] IOptions<AccessOptions> accessOptions, IRoleQuery roleQuery, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return Results.BadRequest();
        }

        var roles = (await roleQuery.SearchAsync(GetReadSpecification(sessionContext, accessOptions.Value).IncludePermissions().AddIds(ids), cancellationToken)).ToList();

        var result = roles.Select(item => new Contracts.v1.Role
        {
            Id = item.Id,
            Name = item.Name,
            Permissions = item.Permissions.Select(permission => new Contracts.v1.Permission
            {
                Id = permission.Id,
                Name = permission.Name,
                Description = permission.Description,
                Status = (int)permission.Status
            }).ToList()
        });

        return Results.File(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(result)), "application/json", "roles.json");
    }

    private static async Task<IResult> PostFile(ISessionContext sessionContext, HttpContext httpContext, [FromServices] IOptions<AccessOptions> accessOptions, [FromServices] IPermissionQuery permissionQuery, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        if (!sessionContext.IsAuthorized)
        {
            return Results.Forbid();
        }

        var form = httpContext.Request.Form;

        if (form.Files.Count == 0)
        {
            return Results.BadRequest();
        }

        var messages = JsonSerializer.Deserialize<List<RegisterRole>>(form.Files[0].OpenReadStream(), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        return await RegisterAsync(messages ?? [], sessionContext, accessOptions.Value, permissionQuery, messageDispatcher, cancellationToken);
    }

    private static async Task<IResult> PostPermissionsAvailability(Guid id, [FromBody] Identifiers<Guid> identifiers, ISessionContext sessionContext, [FromServices] IOptions<AccessOptions> accessOptions, [FromServices] IRoleQuery roleQuery, CancellationToken cancellationToken)
    {
        var permissions = (await roleQuery.PermissionsAsync(GetReadSpecification(sessionContext, accessOptions.Value).AddId(id).AddPermissionIds(identifiers.Values), cancellationToken)).ToList();

        var result = from permissionId in identifiers.Values
            select new IdentifierAvailability<Guid>
            {
                Id = permissionId,
                Active = permissions.Any(item => item.Id.Equals(permissionId))
            };

        return Results.Ok(result);
    }

    private static async Task<IResult> PostSearch(ISessionContext sessionContext, [FromServices] IOptions<AccessOptions> accessOptions, [FromServices] IRoleQuery roleQuery, [FromBody] Contracts.v1.Role.Specification specification)
    {
        if (!sessionContext.IsAuthorized)
        {
            return Results.BadRequest();
        }

        var search = new Query.Role.Specification();

        // Searching across tenants is a cross-tenant action restricted to callers operating in the system tenant;
        // otherwise the search stays scoped to the caller's current operating tenant.
        if (specification.TenantIds.Count > 0 && sessionContext.TenantId.Equals(accessOptions.Value.SystemTenantId))
        {
            search.AddTenantIds(specification.TenantIds);
        }
        else
        {
            search.WithTenantId(sessionContext.TenantId);
        }

        if (!string.IsNullOrWhiteSpace(specification.NameMatch))
        {
            search.WithNameMatch(specification.NameMatch);
        }

        if (specification.ShouldIncludePermissions)
        {
            search.IncludePermissions();
        }

        return Results.Ok((await roleQuery.SearchAsync(search)).Select(Map).ToList());
    }

    private static async Task<IResult> PostUpload(List<RegisterRole> messages, ISessionContext sessionContext, [FromServices] IOptions<AccessOptions> accessOptions, [FromServices] IPermissionQuery permissionQuery, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        return await RegisterAsync(messages, sessionContext, accessOptions.Value, permissionQuery, messageDispatcher, cancellationToken);
    }

    private static async Task<IResult> RegisterAsync(List<RegisterRole> messages, ISessionContext sessionContext, AccessOptions accessOptions, IPermissionQuery permissionQuery, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        if (!messages.Any())
        {
            return Results.BadRequest();
        }

        var registerPermissions = messages.SelectMany(item => item.Permissions).DistinctBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToList();

        if (registerPermissions.Count > 0)
        {
            var specification = new Query.Permission.Specification();

            registerPermissions.ForEach(item => specification.AddName(item.Name));

            var names = (await permissionQuery.SearchAsync(specification, cancellationToken)).Select(item => item.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

            registerPermissions.RemoveAll(item => names.Contains(item.Name));
        }

        // Permissions are shared by all tenants, so registering the missing ones is subject to the same requirement, in
        // the system tenant, as registering them directly.
        if (registerPermissions.Count > 0 && !sessionContext.Session.HasAnyPermission(accessOptions.SystemTenantId, AccessPermissions.Permissions.Register, AccessPermissions.Permissions.Manage))
        {
            return Results.BadRequest($"Could not find the following permissions: {string.Join(", ", registerPermissions.Select(item => $"'{item.Name}'"))}.");
        }

        if (registerPermissions.FirstOrDefault(item => !Enum.IsDefined((PermissionStatus)item.Status)) is { } invalid)
        {
            return Results.BadRequest($"The status '{invalid.Status}' of permission '{invalid.Name}' is invalid.");
        }

        foreach (var registerPermission in registerPermissions)
        {
            var id = registerPermission.Id ?? Guid.NewGuid();

            await messageDispatcher.DispatchAsync(
                () => sessionContext.Audit(new RegisterPermission
                {
                    Id = id,
                    Name = registerPermission.Name,
                    Description = registerPermission.Description,
                    Status = registerPermission.Status
                }),
                () => new Application.RegisterPermission(id, registerPermission.Name, registerPermission.Description, (PermissionStatus)registerPermission.Status, sessionContext.TenantId, sessionContext.Session.IdentityName), cancellationToken);
        }

        foreach (var message in messages)
        {
            await RegisterAsync(message, sessionContext, messageDispatcher, cancellationToken);
        }

        return Results.Accepted();
    }

    // The role is always registered in the tenant that the caller is currently operating in, whatever the uploaded role states.
    private static async Task RegisterAsync(RegisterRole message, ISessionContext sessionContext, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        var roleId = message.Id ?? Guid.NewGuid();

        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new Messages.v1.RegisterRole
            {
                Id = roleId,
                Name = message.Name,
                TenantId = sessionContext.TenantId,
                Permissions = message.Permissions.Select(registerPermission => sessionContext.Audit(new RegisterPermission
                {
                    Id = registerPermission.Id ?? Guid.NewGuid(),
                    Name = registerPermission.Name,
                    Description = registerPermission.Description,
                    Status = registerPermission.Status
                })).ToList()
            }),
            () =>
            {
                var registerRoleParticipantMessage = new Application.RegisterRole(roleId, sessionContext.TenantId, message.Name, sessionContext.TenantId, sessionContext.Session.IdentityName);

                foreach (var permission in message.Permissions)
                {
                    registerRoleParticipantMessage.AddPermissionName(permission.Name);
                }

                return registerRoleParticipantMessage;
            }, cancellationToken);
    }
}