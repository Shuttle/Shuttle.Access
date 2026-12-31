using Asp.Versioning;
using Asp.Versioning.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Shuttle.Access.Application;
using Shuttle.Access.AspNetCore;
using Shuttle.Access.Query;
using Shuttle.Access.SqlServer;
using Shuttle.Access.WebApi.Contracts.v1;
using Shuttle.Contract;
using Shuttle.Mediator;
using ActivateIdentity = Shuttle.Access.WebApi.Contracts.v1.ActivateIdentity;
using AddIdentityAlternateName = Shuttle.Access.Messages.v1.AddIdentityAlternateName;
using ChangePassword = Shuttle.Access.WebApi.Contracts.v1.ChangePassword;
using PromoteIdentityAlternateName = Shuttle.Access.Messages.v1.PromoteIdentityAlternateName;
using RegisterIdentity = Shuttle.Access.WebApi.Contracts.v1.RegisterIdentity;
using RemoveIdentity = Shuttle.Access.Messages.v1.RemoveIdentity;
using RemoveIdentityAlternateName = Shuttle.Access.Messages.v1.RemoveIdentityAlternateName;
using RemoveIdentityExternalLogin = Shuttle.Access.Messages.v1.RemoveIdentityExternalLogin;
using ResetPassword = Shuttle.Access.WebApi.Contracts.v1.ResetPassword;
using SetIdentityDescription = Shuttle.Access.Messages.v1.SetIdentityDescription;
using SetIdentityName = Shuttle.Access.Messages.v1.SetIdentityName;
using SetIdentityRoleStatus = Shuttle.Access.Messages.v1.SetIdentityRoleStatus;
using SetIdentitySignInMethods = Shuttle.Access.Messages.v1.SetIdentitySignInMethods;
using SetIdentityTenantStatus = Shuttle.Access.Messages.v1.SetIdentityTenantStatus;

namespace Shuttle.Access.WebApi;

public static class IdentityEndpoints
{
    private static async Task<IResult> Delete(Guid id, ISessionContext sessionContext, MessageDispatcher messageDispatcher)
    {
        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new RemoveIdentity { Id = id }),
            () => new Application.RemoveIdentity(id, sessionContext.TenantId, sessionContext.Session.IdentityName));

        return Results.Accepted();
    }

    private static async Task<IResult> DeleteAlternateName(Guid id, string name, ISessionContext sessionContext, MessageDispatcher messageDispatcher)
    {
        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new RemoveIdentityAlternateName
            {
                Id = id,
                Name = name
            }),
            () => new Application.RemoveIdentityAlternateName(id, name, sessionContext.TenantId, sessionContext.Session.IdentityName));

        return Results.Accepted();
    }

    /// <remarks>
    ///     The login is given in the query (`method`, `provider`, `subject`), since a provider may be the URI of an issuer.
    /// </remarks>
    private static async Task<IResult> DeleteExternalLogin(Guid id, [FromQuery] int method, [FromQuery] string provider, [FromQuery] string subject, ISessionContext sessionContext, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        if (!((IdentitySignInMethods)method).IsExternal() || string.IsNullOrWhiteSpace(provider) || string.IsNullOrWhiteSpace(subject))
        {
            return Results.BadRequest();
        }

        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new RemoveIdentityExternalLogin
            {
                Id = id,
                Method = method,
                Provider = provider,
                Subject = subject
            }),
            () => new Application.RemoveIdentityExternalLogin(id, (IdentitySignInMethods)method, provider, subject, sessionContext.TenantId, sessionContext.Session.IdentityName),
            cancellationToken);

        return Results.Accepted();
    }

    // An identity may belong to many tenants, so only a caller operating in the system tenant sees all of them; any other
    // caller only sees the identities of the tenant it is currently operating in, without what they have in other tenants.
    private static async Task<IEnumerable<Query.Identity>> SearchAsync(Query.Identity.Specification specification, ISessionContext sessionContext, AccessOptions accessOptions, IIdentityQuery identityQuery, CancellationToken cancellationToken)
    {
        if (sessionContext.TenantId.Equals(accessOptions.SystemTenantId))
        {
            return await identityQuery.SearchAsync(specification, cancellationToken);
        }

        var identities = (await identityQuery.SearchAsync(specification.WithTenantId(sessionContext.TenantId), cancellationToken)).ToList();

        foreach (var identity in identities)
        {
            identity.Roles = identity.Roles.Where(item => item.TenantId.Equals(sessionContext.TenantId)).ToList();
            identity.Tenants = identity.Tenants.Where(item => item.Id.Equals(sessionContext.TenantId)).ToList();
        }

        return identities;
    }

    private static async Task<IResult> Get(ISessionContext sessionContext, IOptions<AccessOptions> accessOptions, IIdentityQuery identityQuery, Guid id, CancellationToken cancellationToken)
    {
        if (!sessionContext.IsAuthorized)
        {
            return Results.Unauthorized();
        }

        var specification = new Query.Identity.Specification().IncludeAlternateNames().IncludeExternalLogins().IncludeTenants().IncludeRoles().IncludePermissions().AddId(id);

        var identity = (await SearchAsync(specification, sessionContext, accessOptions.Value, identityQuery, cancellationToken)).SingleOrDefault();

        return identity != null
            ? Results.Ok(identity)
            : Results.BadRequest();
    }

    private static async Task<IResult> GetPasswordResetToken(IMediator mediator, Guid id)
    {
        var message = new GetPasswordResetToken(id);

        await mediator.SendAsync(message);

        return Results.Ok(message.PasswordResetToken);
    }

    private static Contracts.v1.Identity Map(Query.Identity identity)
    {
        return new()
        {
            Id = identity.Id,
            Name = identity.Name,
            AlternateNames = identity.AlternateNames.OrderBy(item => item).ToList(),
            Description = identity.Description,
            DateRegistered = identity.DateRegistered,
            DateActivated = identity.DateActivated,
            AuthenticatorRegisteredAt = identity.AuthenticatorRegisteredAt,
            RegisteredBy = identity.RegisteredBy,
            SignInMethods = (int)identity.SignInMethods,
            ExternalLogins = identity.ExternalLogins.Select(item => new Contracts.v1.Identity.ExternalLogin
            {
                Method = (int)item.Method,
                Provider = item.Provider,
                Subject = item.Subject,
                LinkedAt = item.LinkedAt
            }).ToList(),
            Roles = identity.Roles.Select(item => new Contracts.v1.Identity.Role
            {
                Id = item.Id,
                Name = item.Name,
                TenantId = item.TenantId,
                TenantName = item.TenantName
            }).OrderBy(item => item.Name).ThenBy(item => item.TenantName).ToList(),
            Tenants = identity.Tenants.Select(item => new Contracts.v1.Identity.Tenant
            {
                Id = item.Id,
                Name = item.Name
            }).OrderBy(item => item.Name).ToList()
        };
    }

    public static WebApplication MapIdentityEndpoints(this WebApplication app, ApiVersionSet versionSet)
    {
        var apiVersion1 = new ApiVersion(1, 0);

        app.MapPatch("/v{version:apiVersion}/identities/{id:Guid}/name", PatchName)
            .WithTags("Identities")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Identities.Manage);

        app.MapPost("/v{version:apiVersion}/identities/{id:Guid}/alternate-names", PostAlternateName)
            .WithTags("Identities")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Identities.Manage);

        app.MapDelete("/v{version:apiVersion}/identities/{id:Guid}/alternate-names/{name}", DeleteAlternateName)
            .WithTags("Identities")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Identities.Manage);

        app.MapPatch("/v{version:apiVersion}/identities/{id:Guid}/alternate-names/promotion", PatchAlternateNamePromotion)
            .WithTags("Identities")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Identities.Manage);

        app.MapPatch("/v{version:apiVersion}/identities/{id:Guid}/sign-in-methods", PatchSignInMethods)
            .WithTags("Identities")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Identities.Manage);

        app.MapDelete("/v{version:apiVersion}/identities/{id:Guid}/external-logins", DeleteExternalLogin)
            .WithTags("Identities")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Identities.Manage);

        app.MapPatch("/v{version:apiVersion}/identities/{id:Guid}/description", PatchDescription)
            .WithTags("Identities")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Identities.Manage);

        app.MapPost("/v{version:apiVersion}/identities/search", PostSearch)
            .WithTags("Identities")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequirePermission(AccessPermissions.Identities.View);

        app.MapGet("/v{version:apiVersion}/identities/{id:Guid}", Get)
            .WithTags("Identities")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequirePermission(AccessPermissions.Identities.View);

        app.MapDelete("/v{version:apiVersion}/identities/{id:Guid}", Delete)
            .WithTags("Identities")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Identities.Remove);

        app.MapPatch("/v{version:apiVersion}/identities/{id:Guid}/roles/{roleId:Guid}/status", PatchRoleStatus)
            .WithTags("Identities")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequirePermission(AccessPermissions.Identities.Manage);

        app.MapPost("/v{version:apiVersion}/identities/{id:Guid}/roles/availability", PostRoleAvailability)
            .WithTags("Identities")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequirePermission(AccessPermissions.Identities.Manage);

        app.MapPatch("/v{version:apiVersion}/identities/{id:Guid}/tenants/{tenantId:Guid}/status", PatchTenantStatus)
            .WithTags("Identities")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Identities.Manage);

        app.MapPost("/v{version:apiVersion}/identities/{id:Guid}/tenants/availability", PostTenantAvailability)
            .WithTags("Identities")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Identities.Manage);

        app.MapPatch("/v{version:apiVersion}/identities/password", PatchPassword)
            .RequireRateLimiting(RateLimiting.SignInPolicyName)
            .WithTags("Identities")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSession();

        app.MapPatch("/v{version:apiVersion}/identities/password/reset", PatchPasswordReset)
            .RequireRateLimiting(RateLimiting.SignInPolicyName)
            .WithTags("Identities")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequirePermission(AccessPermissions.Identities.Manage);

        app.MapPatch("/v{version:apiVersion}/identities/activate", PatchActivate)
            .WithTags("Identities")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Identities.Manage);

        app.MapGet("/v{version:apiVersion}/identities/{id:Guid}/password/reset-token", GetPasswordResetToken)
            .WithTags("Identities")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Identities.Manage);

        app.MapPost("/v{version:apiVersion}/identities/", Post)
            .WithTags("Identities")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireAnySystemPermission(AccessPermissions.Identities.Register, AccessPermissions.Identities.Manage);

        return app;
    }

    private static async Task<IResult> PatchActivate([FromBody] ActivateIdentity message, ISessionContext sessionContext, IIdentityQuery identityQuery, MessageDispatcher messageDispatcher)
    {
        var specification = new Query.Identity.Specification();

        if (message.Id.HasValue)
        {
            specification.AddId(message.Id.Value);
        }
        else
        {
            specification.WithName(message.Name);
        }

        var query = (await identityQuery.SearchAsync(specification)).FirstOrDefault();

        if (query == null)
        {
            return Results.BadRequest();
        }

        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new Messages.v1.ActivateIdentity
            {
                Id = message.Id,
                Name = message.Name
            }),
            () => new Application.ActivateIdentity(message.Id, message.Name, sessionContext.TenantId, sessionContext.Session.IdentityName));

        return Results.Accepted();
    }

    private static async Task<IResult> PatchAlternateNamePromotion(Guid id, [FromBody] PromoteAlternateName message, ISessionContext sessionContext, MessageDispatcher messageDispatcher)
    {
        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new PromoteIdentityAlternateName
            {
                Id = id,
                Name = message.Name,
                Mode = message.Mode
            }),
            () => new Application.PromoteIdentityAlternateName(id, message.Name, (IdentityAlternateNamePromotionMode)message.Mode, sessionContext.TenantId, sessionContext.Session.IdentityName));

        return Results.Accepted();
    }

    private static async Task<IResult> PatchDescription(Guid id, [FromBody] SetDescription message, ISessionContext sessionContext, MessageDispatcher messageDispatcher)
    {
        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new SetIdentityDescription
            {
                Id = id,
                Description = message.Description
            }),
            () => new Application.SetIdentityDescription(id, message.Description, sessionContext.TenantId, sessionContext.Session.IdentityName));

        return Results.Accepted();
    }

    private static async Task<IResult> PatchName(Guid id, [FromBody] SetName message, ISessionContext sessionContext, MessageDispatcher messageDispatcher)
    {
        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new SetIdentityName
            {
                Id = id,
                Name = message.Name
            }),
            () => new Application.SetIdentityName(id, message.Name, sessionContext.TenantId, sessionContext.Session.IdentityName));

        return Results.Accepted();
    }

    private static async Task<IResult> PatchPassword([FromBody] ChangePassword message, ISessionContext sessionContext, IOptions<AccessOptions> accessOptions, IMediator mediator)
    {
        if (!sessionContext.IsAuthorized || (message.Id.HasValue && !sessionContext.Session.HasPermission(sessionContext.TenantId, AccessPermissions.Identities.Manage)))
        {
            return Results.Unauthorized();
        }

        // Changing another identity's password is an identity-management action, restricted to the system tenant;
        // changing one's own password (no Id, just the caller's session) is unaffected.
        if (message.Id.HasValue && !sessionContext.TenantId.Equals(accessOptions.Value.SystemTenantId))
        {
            return Results.Forbid();
        }

        if (!message.Id.HasValue && !message.Token.HasValue)
        {
            return Results.BadRequest();
        }

        await mediator.SendAsync(message.Id.HasValue
            ? Application.ChangePassword.UseId(message.Id.Value, message.NewPassword, sessionContext.TenantId, sessionContext.Session.IdentityName)
            : Application.ChangePassword.UseToken(message.Token!.Value, message.NewPassword, sessionContext.TenantId, sessionContext.Session.IdentityName));

        return Results.Accepted();
    }

    private static async Task<IResult> PatchPasswordReset([FromBody] ResetPassword message, ISessionContext sessionContext, IMediator mediator, HttpContext httpContext)
    {
        if (!sessionContext.IsAuthorized)
        {
            return Results.Unauthorized();
        }

        await mediator.SendAsync(new Application.ResetPassword(message.Name, message.Password, message.PasswordResetToken, sessionContext.TenantId, sessionContext.Session.IdentityName));

        return Results.Ok();
    }

    private static async Task<IResult> PatchRoleStatus(Guid id, Guid roleId, [FromBody] SetActiveStatus message, ISessionContext sessionContext, IOptions<AccessOptions> accessOptions, IMediator mediator, IRoleQuery roleQuery, IIdentityQuery identityQuery, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        var identity = (await identityQuery.FindAsync(new Query.Identity.Specification().AddId(id).IncludeTenants(), cancellationToken)).GuardAgainstRecordNotFound(id);

        var role = (await roleQuery.FindAsync(new Query.Role.Specification().AddId(roleId), cancellationToken)).GuardAgainstRecordNotFound(roleId);

        if (identity.Tenants.All(e => e.Id != role.TenantId))
        {
            return Results.BadRequest($"Identity '{identity.Name}' is not in tenant with id '{role.TenantId}'.");
        }

        // Applying a role that belongs to a tenant other than the one the caller is currently operating in is a
        // cross-tenant action restricted to callers operating in the system tenant.
        if (!role.TenantId.Equals(sessionContext.TenantId) && !sessionContext.TenantId.Equals(accessOptions.Value.SystemTenantId))
        {
            return Results.Forbid();
        }

        if (!message.Active)
        {
            var reviewIdentityRoleRemoval = new ReviewIdentityRoleRemoval(sessionContext.TenantId, roleId);

            await mediator.SendAsync(reviewIdentityRoleRemoval, cancellationToken);

            if (reviewIdentityRoleRemoval.IsLastAdministrator)
            {
                return Results.BadRequest("The user cannot be removed from the administrator role as this is the last administrator.");
            }
        }

        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new SetIdentityRoleStatus
            {
                IdentityId = id,
                RoleId = roleId,
                Active = message.Active
            }),
            () => new Application.SetIdentityRoleStatus(id, roleId, message.Active, sessionContext.TenantId, sessionContext.Session.IdentityName),
            cancellationToken);

        return Results.Accepted();
    }

    private static async Task<IResult> PatchSignInMethods(Guid id, [FromBody] SetSignInMethods message, ISessionContext sessionContext, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        var signInMethods = (IdentitySignInMethods)Guard.AgainstNull(message).SignInMethods;

        if (!signInMethods.IsValid())
        {
            return Results.BadRequest(string.Format(Resources.SignInMethodsInvalidException, message.SignInMethods));
        }

        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new SetIdentitySignInMethods
            {
                Id = id,
                SignInMethods = message.SignInMethods
            }),
            () => new Application.SetIdentitySignInMethods(id, signInMethods, sessionContext.TenantId, sessionContext.Session.IdentityName),
            cancellationToken);

        return Results.Accepted();
    }

    private static async Task<IResult> PatchTenantStatus(Guid id, Guid tenantId, [FromBody] SetActiveStatus message, ISessionContext sessionContext, MessageDispatcher messageDispatcher)
    {
        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new SetIdentityTenantStatus
            {
                IdentityId = id,
                TenantId = tenantId,
                Active = message.Active
            }),
            () => new Application.SetIdentityTenantStatus(id, tenantId, message.Active, sessionContext.TenantId, sessionContext.Session.IdentityName));

        return Results.Accepted();
    }

    private static async Task<IResult> Post(ISessionContext sessionContext, ITenantQuery tenantQuery, IRoleQuery roleQuery, IHashingService hashingService, [FromBody] RegisterIdentity message, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        Guard.AgainstNull(message);

        if (string.IsNullOrWhiteSpace(message.Name))
        {
            return Results.BadRequest($"'{nameof(message.Name)}' is required.");
        }

        if (!sessionContext.IsAuthorized)
        {
            return Results.Unauthorized();
        }

        // The endpoint already requires the caller to be operating in the system tenant with the
        // Identities.Register permission, so registration is not further constrained per target role/tenant.
        var roleIds = new List<Guid>();
        var tenantIds = new List<Guid>();

        if (message.RoleIds.Count > 0)
        {
            var roles = (await roleQuery.SearchAsync(new Query.Role.Specification().AddIds(message.RoleIds), cancellationToken)).ToList();

            roleIds.AddRange(roles.Select(item => item.Id));
            tenantIds.AddRange(roles.Select(item => item.TenantId).Distinct());
        }

        if (message.TenantIds.Count > 0)
        {
            var tenants = (await tenantQuery.SearchAsync(new Query.Tenant.Specification().AddIds(message.TenantIds), cancellationToken)).ToList();

            foreach (var tenantId in tenants.Select(item => item.Id).Distinct())
            {
                if (!tenantIds.Contains(tenantId))
                {
                    tenantIds.Add(tenantId);
                }
            }
        }

        var signInMethods = message.SignInMethods.HasValue ? (IdentitySignInMethods)message.SignInMethods.Value : Identity.DefaultSignInMethods;

        if (!signInMethods.IsValid())
        {
            return Results.BadRequest(string.Format(Resources.SignInMethodsInvalidException, message.SignInMethods));
        }

        if (!string.IsNullOrWhiteSpace(message.Password) && !signInMethods.Allows(IdentitySignInMethods.Password))
        {
            return Results.BadRequest(string.Format(Resources.PasswordSignInNotAllowedException, message.Name));
        }

        // the caller may supply the id, so that it may use the same id for its own records of the identity
        var identityId = message.Id is { } id && id != Guid.Empty ? id : Guid.NewGuid();
        var passwordHash = string.IsNullOrWhiteSpace(message.Password) ? [] : hashingService.HashPassword(message.Password);

        await messageDispatcher.DispatchAsync(
            () => new Messages.v1.RegisterIdentity
            {
                Id = identityId,
                Name = message.Name,
                Description = message.Description,
                RegisteredBy = sessionContext.Session.IdentityName,
                AuditTenantId = sessionContext.TenantId,
                AuditIdentityName = sessionContext.Session.IdentityName,
                Activated = true,
                RoleIds = roleIds,
                TenantIds = tenantIds,
                PasswordHash = passwordHash,
                SignInMethods = (int)signInMethods
            },
            () => new Application.RegisterIdentity(identityId, message.Name, message.Description, passwordHash, sessionContext.Session.IdentityName, true, sessionContext.TenantId, sessionContext.Session.IdentityName)
                .AddRoleIds(roleIds)
                .AddTenantIds(tenantIds)
                .WithSignInMethods(signInMethods),
            cancellationToken);

        return Results.Accepted();
    }

    private static async Task<IResult> PostAlternateName(Guid id, [FromBody] AddAlternateName message, ISessionContext sessionContext, MessageDispatcher messageDispatcher)
    {
        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new AddIdentityAlternateName
            {
                Id = id,
                Name = message.Name
            }),
            () => new Application.AddIdentityAlternateName(id, message.Name, sessionContext.TenantId, sessionContext.Session.IdentityName));

        return Results.Accepted();
    }

    private static async Task<IResult> PostRoleAvailability(ISessionContext sessionContext, IOptions<AccessOptions> accessOptions, IIdentityQuery identityQuery, Guid id, [FromBody] Identifiers<Guid> identifiers, CancellationToken cancellationToken)
    {
        if (!sessionContext.IsAuthorized)
        {
            return Results.Unauthorized();
        }

        var specification = new Query.Identity.Specification().AddId(id);

        if (!sessionContext.TenantId.Equals(accessOptions.Value.SystemTenantId))
        {
            specification.WithTenantId(sessionContext.TenantId);
        }

        var roles = (await identityQuery.RoleIdsAsync(specification, cancellationToken)).ToList();

        return Results.Ok(from roleId in identifiers.Values select new IdentifierAvailability<Guid> { Id = roleId, Active = roles.Any(item => item.Equals(roleId)) });
    }

    private static async Task<IResult> PostSearch(ISessionContext sessionContext, IOptions<AccessOptions> accessOptions, IIdentityQuery identityQuery, [FromBody] Contracts.v1.Identity.Specification specification, CancellationToken cancellationToken)
    {
        var search = new Query.Identity.Specification().AddIds(specification.Ids);

        if (!string.IsNullOrWhiteSpace(specification.Name))
        {
            search.WithName(specification.Name);
        }

        if (!string.IsNullOrWhiteSpace(specification.NameMatch))
        {
            search.WithNameMatch(specification.NameMatch);
        }

        if (specification.ShouldIncludeAlternateNames)
        {
            search.IncludeAlternateNames();
        }

        if (specification.ShouldIncludeExternalLogins)
        {
            search.IncludeExternalLogins();
        }

        if (specification.SignInMethod.HasValue)
        {
            search.WithSignInMethod((IdentitySignInMethods)specification.SignInMethod.Value);
        }

        if (specification.ShouldIncludePermissions)
        {
            search.IncludePermissions();
        }

        if (specification.ShouldIncludeRoles)
        {
            search.IncludeRoles();
        }

        if (specification.ShouldIncludeTenants)
        {
            search.IncludeTenants();
        }

        return Results.Ok((await SearchAsync(search, sessionContext, accessOptions.Value, identityQuery, cancellationToken)).Select(Map).ToList());
    }

    private static async Task<IResult> PostTenantAvailability(Guid id, [FromBody] Identifiers<Guid> identifiers, IIdentityQuery identityQuery)
    {
        var tenants = (await identityQuery.TenantIdsAsync(new Query.Identity.Specification().AddId(id).IncludeTenants())).ToList();

        return Results.Ok(from tenantId in identifiers.Values select new IdentifierAvailability<Guid> { Id = tenantId, Active = tenants.Any(item => item.Equals(tenantId)) });
    }
}