using Asp.Versioning;
using Asp.Versioning.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Shuttle.Access.AspNetCore;
using Shuttle.Access.Messages.v1;
using Shuttle.Access.WebApi.Contracts.v1;
using ClientRegistered = Shuttle.Access.WebApi.Contracts.v1.ClientRegistered;
using RegisterClient = Shuttle.Access.WebApi.Contracts.v1.RegisterClient;
using SetClientSecret = Shuttle.Access.WebApi.Contracts.v1.SetClientSecret;

namespace Shuttle.Access.WebApi;

/// <summary>
///     OAuth2 / OpenID Connect clients.  Clients are not tenant-owned, so every endpoint requires a system permission.
///     Requests are validated against the client rules before they are dispatched, since a rule broken while the
///     message is processed asynchronously would otherwise go unreported.
/// </summary>
public static class ClientEndpoints
{
    private static async Task<IResult> Delete(Guid id, ISessionContext sessionContext, IClientQuery clientQuery, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        if (await FindAsync(clientQuery, id, cancellationToken) == null)
        {
            return Results.NotFound();
        }

        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new SetClientStatus { Id = id, Status = (int)ClientStatus.Removed }),
            () => new Application.SetClientStatus(id, ClientStatus.Removed, sessionContext.TenantId, sessionContext.Session.IdentityName),
            cancellationToken);

        return Results.Accepted();
    }

    private static async Task<IResult> DeleteRedirectUri(Guid id, ClientRedirectUriType type, string uri, ISessionContext sessionContext, IClientQuery clientQuery, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        var client = await FindAsync(clientQuery, id, cancellationToken);
        var value = (uri ?? string.Empty).Trim();

        if (client == null || !GetRedirectUris(client, type).Contains(value, StringComparer.Ordinal))
        {
            return Results.NotFound();
        }

        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new RemoveClientRedirectUri { Id = id, Type = (int)type, Uri = value }),
            () => new Application.RemoveClientRedirectUri(id, type, value, sessionContext.TenantId, sessionContext.Session.IdentityName),
            cancellationToken);

        return Results.Accepted();
    }

    private static async Task<Query.Client?> FindAsync(IClientQuery clientQuery, Guid id, CancellationToken cancellationToken)
    {
        return (await clientQuery.SearchAsync(new Query.Client.Specification().AddId(id), cancellationToken)).SingleOrDefault();
    }

    private static async Task<IResult> Get(Guid id, IClientQuery clientQuery, CancellationToken cancellationToken)
    {
        var client = await FindAsync(clientQuery, id, cancellationToken);

        return client != null ? Results.Ok(Map(client)) : Results.NotFound();
    }

    private static async Task<string?> GetIdentityErrorAsync(IIdentityQuery identityQuery, Guid? identityId, CancellationToken cancellationToken)
    {
        if (!identityId.HasValue || identityId.Value == Guid.Empty)
        {
            return null;
        }

        return await identityQuery.CountAsync(new Query.Identity.Specification().AddId(identityId.Value), cancellationToken) == 0
            ? $"Could not find an identity with id '{identityId.Value}'."
            : null;
    }

    private static List<string> GetRedirectUris(Query.Client client, ClientRedirectUriType type)
    {
        return type == ClientRedirectUriType.SignIn ? client.RedirectUris : client.PostLogoutRedirectUris;
    }

    private static Contracts.v1.Client Map(Query.Client client)
    {
        return new()
        {
            Id = client.Id,
            ClientId = client.ClientId,
            DisplayName = client.DisplayName,
            ClientType = (int)client.ClientType,
            ClientTypeName = client.ClientType.ToString(),
            ApplicationType = (int)client.ApplicationType,
            ApplicationTypeName = client.ApplicationType.ToString(),
            ConsentType = (int)client.ConsentType,
            ConsentTypeName = client.ConsentType.ToString(),
            IdentityId = client.IdentityId,
            IdentityName = client.IdentityName,
            RedirectUris = client.RedirectUris,
            PostLogoutRedirectUris = client.PostLogoutRedirectUris,
            GrantTypes = client.GrantTypes,
            Scopes = client.Scopes,
            JsonWebKeySet = client.JsonWebKeySet,
            HasSecret = client.HasSecret,
            SecretSetAt = client.SecretSetAt,
            SecretExpiresAt = client.SecretExpiresAt,
            Status = (int)client.Status,
            StatusName = client.Status.ToString()
        };
    }

    private static ClientConfiguration Map(Contracts.v1.ClientConfiguration configuration)
    {
        return new()
        {
            DisplayName = configuration.DisplayName,
            IdentityId = configuration.IdentityId,
            GrantTypes = configuration.GrantTypes,
            Scopes = configuration.Scopes,
            JsonWebKeySet = configuration.JsonWebKeySet
        };
    }

    public static WebApplication MapClientEndpoints(this WebApplication app, ApiVersionSet versionSet)
    {
        var apiVersion1 = new ApiVersion(1, 0);

        app.MapPost("/v{version:apiVersion}/clients/search", Search)
            .WithTags("Clients")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Clients.View);

        app.MapGet("/v{version:apiVersion}/clients/{id:Guid}", Get)
            .WithTags("Clients")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Clients.View);

        app.MapPost("/v{version:apiVersion}/clients", Post)
            .WithTags("Clients")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireAnySystemPermission(AccessPermissions.Clients.Register, AccessPermissions.Clients.Manage);

        app.MapPut("/v{version:apiVersion}/clients/{id:Guid}/configuration", PutConfiguration)
            .WithTags("Clients")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Clients.Manage);

        app.MapPost("/v{version:apiVersion}/clients/{id:Guid}/secret", PostSecret)
            .WithTags("Clients")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Clients.Manage);

        app.MapPatch("/v{version:apiVersion}/clients/{id:Guid}/status", PatchStatus)
            .WithTags("Clients")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Clients.Manage);

        app.MapPost("/v{version:apiVersion}/clients/{id:Guid}/redirect-uris", (Guid id, [FromBody] AddRedirectUri message, ISessionContext sessionContext, IOptions<AccessOptions> accessOptions, IClientQuery clientQuery, MessageDispatcher messageDispatcher, CancellationToken cancellationToken) => PostRedirectUri(id, ClientRedirectUriType.SignIn, message, sessionContext, accessOptions, clientQuery, messageDispatcher, cancellationToken))
            .WithTags("Clients")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Clients.Manage);

        app.MapDelete("/v{version:apiVersion}/clients/{id:Guid}/redirect-uris", (Guid id, [FromQuery] string uri, ISessionContext sessionContext, IClientQuery clientQuery, MessageDispatcher messageDispatcher, CancellationToken cancellationToken) => DeleteRedirectUri(id, ClientRedirectUriType.SignIn, uri, sessionContext, clientQuery, messageDispatcher, cancellationToken))
            .WithTags("Clients")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Clients.Manage);

        app.MapPost("/v{version:apiVersion}/clients/{id:Guid}/post-logout-redirect-uris", (Guid id, [FromBody] AddRedirectUri message, ISessionContext sessionContext, IOptions<AccessOptions> accessOptions, IClientQuery clientQuery, MessageDispatcher messageDispatcher, CancellationToken cancellationToken) => PostRedirectUri(id, ClientRedirectUriType.PostLogout, message, sessionContext, accessOptions, clientQuery, messageDispatcher, cancellationToken))
            .WithTags("Clients")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Clients.Manage);

        app.MapDelete("/v{version:apiVersion}/clients/{id:Guid}/post-logout-redirect-uris", (Guid id, [FromQuery] string uri, ISessionContext sessionContext, IClientQuery clientQuery, MessageDispatcher messageDispatcher, CancellationToken cancellationToken) => DeleteRedirectUri(id, ClientRedirectUriType.PostLogout, uri, sessionContext, clientQuery, messageDispatcher, cancellationToken))
            .WithTags("Clients")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Clients.Manage);

        app.MapDelete("/v{version:apiVersion}/clients/{id:Guid}", Delete)
            .WithTags("Clients")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSystemPermission(AccessPermissions.Clients.Manage);

        return app;
    }

    private static Messages.v1.ClientConfiguration MapMessage(ClientConfiguration configuration)
    {
        return new()
        {
            DisplayName = configuration.DisplayName,
            IdentityId = configuration.IdentityId,
            GrantTypes = configuration.GrantTypes,
            Scopes = configuration.Scopes,
            JsonWebKeySet = configuration.JsonWebKeySet
        };
    }

    private static async Task<IResult> PatchStatus(Guid id, [FromBody] SetStatus message, ISessionContext sessionContext, IClientQuery clientQuery, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        var status = (ClientStatus)message.Status;

        if (status is not (ClientStatus.Active or ClientStatus.Deactivated))
        {
            return Results.BadRequest($"Status '{message.Status}' is invalid: use {(int)ClientStatus.Active} (active) or {(int)ClientStatus.Deactivated} (deactivated).");
        }

        if (await FindAsync(clientQuery, id, cancellationToken) == null)
        {
            return Results.NotFound();
        }

        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new SetClientStatus { Id = id, Status = (int)status }),
            () => new Application.SetClientStatus(id, status, sessionContext.TenantId, sessionContext.Session.IdentityName),
            cancellationToken);

        return Results.Accepted();
    }

    private static async Task<IResult> Post([FromBody] RegisterClient message, ISessionContext sessionContext, IClientQuery clientQuery, IIdentityQuery identityQuery, IClientSecretGenerator clientSecretGenerator, IHashingService hashingService, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined((ClientType)message.ClientType) || !Enum.IsDefined((ClientApplicationType)message.ApplicationType) || !Enum.IsDefined((ClientConsentType)message.ConsentType))
        {
            return Results.BadRequest("The client type, application type or consent type is invalid.");
        }

        if (await clientQuery.ContainsAsync(new Query.Client.Specification().AddClientId(message.ClientId), cancellationToken))
        {
            return Results.Conflict($"There is already a client with client id '{message.ClientId}'.");
        }

        var identityError = await GetIdentityErrorAsync(identityQuery, message.IdentityId, cancellationToken);

        if (identityError != null)
        {
            return Results.BadRequest(identityError);
        }

        var id = message.Id ?? Guid.NewGuid();
        var clientType = (ClientType)message.ClientType;
        var applicationType = (ClientApplicationType)message.ApplicationType;
        var consentType = (ClientConsentType)message.ConsentType;
        var configuration = Map(message);
        var secret = message.GenerateSecret ? clientSecretGenerator.Generate() : string.Empty;
        var secretHash = message.GenerateSecret ? hashingService.HashPassword(secret) : [];

        // the same rules the participant applies, so that a broken rule is reported rather than lost on the bus
        try
        {
            var client = new Client();

            client.Register(message.ClientId, configuration.DisplayName, clientType, applicationType, consentType);
            _ = client.Configure(configuration).ToList();

            if (message.GenerateSecret)
            {
                client.SetSecret(secretHash, DateTimeOffset.UtcNow, message.SecretExpiresAt);
            }
        }
        catch (DomainException ex)
        {
            return Results.BadRequest(ex.Message);
        }

        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new Messages.v1.RegisterClient
            {
                Id = id,
                ClientId = message.ClientId,
                ClientType = message.ClientType,
                ApplicationType = message.ApplicationType,
                ConsentType = message.ConsentType,
                Configuration = MapMessage(configuration),
                SecretHash = secretHash,
                SecretExpiresAt = message.SecretExpiresAt
            }),
            () => new Application.RegisterClient(id, message.ClientId, clientType, applicationType, consentType, configuration, sessionContext.TenantId, sessionContext.Session.IdentityName)
            {
                SecretHash = secretHash,
                SecretExpiresAt = message.SecretExpiresAt
            },
            cancellationToken);

        return Results.Accepted($"/v1/clients/{id}", new ClientRegistered
        {
            Id = id,
            Secret = secret,
            SecretExpiresAt = message.GenerateSecret ? message.SecretExpiresAt : null
        });
    }

    private static async Task<IResult> PostRedirectUri(Guid id, ClientRedirectUriType type, AddRedirectUri message, ISessionContext sessionContext, IOptions<AccessOptions> accessOptions, IClientQuery clientQuery, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        var client = await FindAsync(clientQuery, id, cancellationToken);

        if (client == null)
        {
            return Results.NotFound();
        }

        var uri = (message.Uri ?? string.Empty).Trim();
        var error = Client.GetRedirectUriError(uri, client.ApplicationType, accessOptions.Value.ClientRegistration.AllowHttpRedirectUris);

        if (error != null)
        {
            return Results.BadRequest(error);
        }

        if (GetRedirectUris(client, type).Contains(uri, StringComparer.Ordinal))
        {
            return Results.Conflict(string.Format(Resources.ClientRedirectUriExistsException, client.ClientId, uri));
        }

        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new AddClientRedirectUri { Id = id, Type = (int)type, Uri = uri }),
            () => new Application.AddClientRedirectUri(id, type, uri, sessionContext.TenantId, sessionContext.Session.IdentityName),
            cancellationToken);

        return Results.Accepted();
    }

    private static async Task<IResult> PostSecret(Guid id, [FromBody] SetClientSecret message, ISessionContext sessionContext, IClientQuery clientQuery, IClientSecretGenerator clientSecretGenerator, IHashingService hashingService, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        var client = await FindAsync(clientQuery, id, cancellationToken);

        if (client == null)
        {
            return Results.NotFound();
        }

        if (client.ClientType != ClientType.Confidential)
        {
            return Results.BadRequest(Resources.ClientPublicCredentialNotAllowed);
        }

        if (message.ExpiresAt.HasValue && message.ExpiresAt.Value <= DateTimeOffset.UtcNow)
        {
            return Results.BadRequest(Resources.ClientSecretExpiresAtInvalid);
        }

        var secret = clientSecretGenerator.Generate();
        var secretHash = hashingService.HashPassword(secret);

        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new Messages.v1.SetClientSecret
            {
                Id = id,
                SecretHash = secretHash,
                ExpiresAt = message.ExpiresAt
            }),
            () => new Application.SetClientSecret(id, secretHash, message.ExpiresAt, sessionContext.TenantId, sessionContext.Session.IdentityName),
            cancellationToken);

        return Results.Ok(new ClientSecret
        {
            Secret = secret,
            ExpiresAt = message.ExpiresAt
        });
    }

    private static async Task<IResult> PutConfiguration(Guid id, [FromBody] Contracts.v1.ClientConfiguration message, ISessionContext sessionContext, IClientQuery clientQuery, IIdentityQuery identityQuery, MessageDispatcher messageDispatcher, CancellationToken cancellationToken)
    {
        var client = await FindAsync(clientQuery, id, cancellationToken);

        if (client == null)
        {
            return Results.NotFound();
        }

        var identityError = await GetIdentityErrorAsync(identityQuery, message.IdentityId, cancellationToken);

        if (identityError != null)
        {
            return Results.BadRequest(identityError);
        }

        var configuration = Map(message);
        var errors = Client.GetConfigurationErrors(client.ClientType, configuration, client.HasSecret);

        if (errors.Count > 0)
        {
            return Results.BadRequest(string.Join(" ", errors));
        }

        await messageDispatcher.DispatchAsync(
            () => sessionContext.Audit(new SetClientConfiguration
            {
                Id = id,
                Configuration = MapMessage(configuration)
            }),
            () => new Application.SetClientConfiguration(id, configuration, sessionContext.TenantId, sessionContext.Session.IdentityName),
            cancellationToken);

        return Results.Accepted();
    }

    private static async Task<IResult> Search([FromBody] Contracts.v1.Client.Specification specification, IClientQuery clientQuery, CancellationToken cancellationToken)
    {
        var search = new Query.Client.Specification();

        if (!string.IsNullOrWhiteSpace(specification.Match))
        {
            search.WithMatch(specification.Match);
        }

        search.AddIds(specification.Ids);

        foreach (var clientId in specification.ClientIds)
        {
            search.AddClientId(clientId);
        }

        return Results.Ok((await clientQuery.SearchAsync(search, cancellationToken)).Select(Map).ToList());
    }
}