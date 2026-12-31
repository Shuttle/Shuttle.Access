using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shuttle.Contract;
using Shuttle.Mediator;

namespace Shuttle.Access.Application;

public class ConfigureApplicationParticipant(ILogger<ConfigureApplicationParticipant> logger, IOptions<AccessOptions> accessOptions, IMediator mediator, ITenantQuery tenantQuery, IRoleQuery roleQuery, IPermissionQuery permissionQuery, IIdentityQuery identityQuery, IClientQuery clientQuery, IHashingService hashingService)
    : IParticipant<ConfigureApplication>
{
    private readonly List<string> _permissions =
    [
        AccessPermissions.Administrator,
        AccessPermissions.Clients.Manage,
        AccessPermissions.Clients.Register,
        AccessPermissions.Clients.View,
        AccessPermissions.Identities.Activate,
        AccessPermissions.Identities.Manage,
        AccessPermissions.Identities.Register,
        AccessPermissions.Identities.Remove,
        AccessPermissions.Identities.View,
        AccessPermissions.IdentityTenants.View,
        AccessPermissions.IdentityTenants.Remove,
        AccessPermissions.IdentityTenants.Manage,
        AccessPermissions.Roles.View,
        AccessPermissions.Roles.Manage,
        AccessPermissions.Roles.Register,
        AccessPermissions.Roles.Remove,
        AccessPermissions.Permissions.Manage,
        AccessPermissions.Permissions.Register,
        AccessPermissions.Permissions.View,
        AccessPermissions.Sessions.Manage,
        AccessPermissions.Sessions.Register,
        AccessPermissions.Sessions.View,
        AccessPermissions.Subscriptions.Manage,
        AccessPermissions.Subscriptions.Register,
        AccessPermissions.Subscriptions.View,
        AccessPermissions.TenantAccessGrants.Delegate,
        AccessPermissions.TenantAccessGrants.Manage,
        AccessPermissions.TenantAccessGrants.View,
        AccessPermissions.Tenants.View,
        AccessPermissions.Tenants.Register,
        AccessPermissions.Tenants.Manage
    ];

    public async Task HandleAsync(ConfigureApplication message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        var systemTenantId = accessOptions.Value.SystemTenantId;

        var registerTenant = new RegisterTenant(systemTenantId, accessOptions.Value.SystemTenantName, TenantStatus.Active, systemTenantId, "system");

        await mediator.SendAsync(registerTenant, cancellationToken);

        var getEventSourcingCounts = new GetEventSourcingCounts();

        await mediator.SendAsync(getEventSourcingCounts, cancellationToken);

        if (getEventSourcingCounts.HasUnsequencedPrimitiveEvents || getEventSourcingCounts.HasWaitingProjections)
        {
            message.Retry();
            return;
        }

        foreach (var permission in _permissions)
        {
            if (await permissionQuery.ContainsAsync(new Query.Permission.Specification().AddName(permission), cancellationToken))
            {
                continue;
            }

            logger.LogDebug("Registering permission '{Permission}'.", permission);

            var registerPermissionMessage = new RegisterPermission(Guid.NewGuid(), permission, string.Empty, PermissionStatus.Active, systemTenantId, "system");

            await mediator.SendAsync(registerPermissionMessage, cancellationToken);
        }

        var permissionSpecification = new Query.Permission.Specification();

        foreach (var permission in _permissions)
        {
            permissionSpecification.AddName(permission);
        }

        var timeout = DateTimeOffset.Now.Add(message.Timeout);

        while (await permissionQuery.CountAsync(permissionSpecification, cancellationToken) != _permissions.Count && DateTimeOffset.Now < timeout)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken).WaitAsync(cancellationToken);
        }

        if (await permissionQuery.CountAsync(permissionSpecification, cancellationToken) != _permissions.Count)
        {
            throw new ApplicationException(Resources.PermissionsException);
        }

        /*
         * System Tenant
         */
        var tenantSpecification = new Query.Tenant.Specification()
            .AddId(systemTenantId);

        var systemTenantExists = await tenantQuery.CountAsync(tenantSpecification, cancellationToken) > 0;

        if (systemTenantExists)
        {
            logger.LogInformation("Found system tenant '{SystemTenantName}' with id '{SystemTenantId}'.", accessOptions.Value.SystemTenantName, systemTenantId);
        }
        else
        {
            logger.LogInformation("Registering system tenant '{SystemTenantName}' with id '{SystemTenantId}'.", accessOptions.Value.SystemTenantName, systemTenantId);

            timeout = DateTimeOffset.Now.Add(message.Timeout);

            while (await tenantQuery.CountAsync(tenantSpecification, cancellationToken) == 0 && DateTimeOffset.Now < timeout)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken).WaitAsync(cancellationToken);
            }

            if (await tenantQuery.CountAsync(tenantSpecification, cancellationToken) == 0)
            {
                throw new ApplicationException(Resources.SystemTenantException);
            }
        }

        /*
         * Administrator Role
         */
        var roleSpecification = new Query.Role.Specification()
            .WithTenantId(systemTenantId)
            .AddName("Access Administrator");

        var administratorRole = (await roleQuery.SearchAsync(roleSpecification, cancellationToken)).FirstOrDefault();

        if (administratorRole != null)
        {
            logger.LogDebug("Found role 'Access Administrator' with id '{AdministratorRoleId}'.", administratorRole.Id);
        }
        else
        {
            logger.LogDebug("Registering role 'Access Administrator'.");

            var administratorPermission = (await permissionQuery.SearchAsync(new Query.Permission.Specification().AddName(AccessPermissions.Administrator), cancellationToken)).FirstOrDefault();

            if (administratorPermission == null)
            {
                throw new ApplicationException(Resources.AdministratorPermissionException);
            }

            await mediator.SendAsync(new RegisterRole(Guid.NewGuid(), systemTenantId, "Access Administrator", systemTenantId, "system").AddPermissionId(administratorPermission.Id), cancellationToken);

            timeout = DateTimeOffset.Now.Add(message.Timeout);

            while (await roleQuery.CountAsync(roleSpecification, cancellationToken) == 0 && DateTimeOffset.Now < timeout)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken).WaitAsync(cancellationToken);
            }

            administratorRole = (await roleQuery.SearchAsync(roleSpecification, cancellationToken)).FirstOrDefault();

            if (administratorRole == null)
            {
                throw new ApplicationException(Resources.AdministratorRoleException);
            }
        }

        var role = (await roleQuery.SearchAsync(roleSpecification, cancellationToken)).SingleOrDefault();

        if (role == null)
        {
            throw new ApplicationException(Resources.AdministratorRoleException);
        }

        logger.LogDebug("Registering system administrator with identity name '{SystemAdministratorIdentityName}'.", accessOptions.Value.SystemAdministratorIdentityName);

        var systemAdministrator = (await identityQuery.SearchAsync(new Query.Identity.Specification()
            .WithTenantId(systemTenantId)
            .WithName(accessOptions.Value.SystemAdministratorIdentityName), cancellationToken)).FirstOrDefault();

        // the system administrator is registered with a password, so password sign-in has to be allowed explicitly
        var registerIdentityMessage = new RegisterIdentity(systemAdministrator?.Id ?? Guid.NewGuid(), accessOptions.Value.SystemAdministratorIdentityName, string.Empty, hashingService.HashPassword(accessOptions.Value.SystemAdministratorPassword), "system://access", true, systemTenantId, "system")
            .WithSignInMethods(IdentitySignInMethods.All)
            .AddTenantId(systemTenantId)
            .AddRoleId(administratorRole.Id);

        await mediator.SendAsync(registerIdentityMessage, cancellationToken);

        // an administrator registered before the sign-in methods existed has the default methods, which exclude `Password`,
        // so that it would no longer be able to sign in: password sign-in is allowed once, unless the methods have been set
        if (systemAdministrator != null)
        {
            var allowLegacyPasswordSignIn = new AllowLegacyPasswordSignIn(systemAdministrator.Id, systemTenantId, "system");

            await mediator.SendAsync(allowLegacyPasswordSignIn, cancellationToken);

            if (allowLegacyPasswordSignIn.Allowed)
            {
                logger.LogInformation("Password sign-in has been allowed for the existing system administrator '{SystemAdministratorIdentityName}'.", accessOptions.Value.SystemAdministratorIdentityName);
            }
        }

        await SeedClientsAsync(systemTenantId, cancellationToken);
    }

    private async Task SeedClientsAsync(Guid systemTenantId, CancellationToken cancellationToken)
    {
        foreach (var seedClient in accessOptions.Value.ClientRegistration.SeedClients)
        {
            if (await clientQuery.ContainsAsync(new Query.Client.Specification().AddClientId(seedClient.ClientId), cancellationToken))
            {
                logger.LogDebug("Found seed client '{ClientId}'.", seedClient.ClientId);
                continue;
            }

            Guid? identityId = null;

            if (!string.IsNullOrWhiteSpace(seedClient.IdentityName))
            {
                identityId = (await identityQuery.SearchAsync(new Query.Identity.Specification().WithName(seedClient.IdentityName), cancellationToken)).FirstOrDefault()?.Id;

                if (!identityId.HasValue)
                {
                    identityId = Guid.NewGuid();

                    logger.LogDebug("Registering identity '{IdentityName}' for seed client '{ClientId}'.", seedClient.IdentityName, seedClient.ClientId);

                    // no password: the identity cannot sign in, and is only used by the client's `client_credentials` grant
                    await mediator.SendAsync(new RegisterIdentity(identityId.Value, seedClient.IdentityName, $"Identity of client '{seedClient.ClientId}'.", [], "system://access", true, systemTenantId, "system"), cancellationToken);
                }
            }

            logger.LogDebug("Registering seed client '{ClientId}'.", seedClient.ClientId);

            var configuration = new ClientConfiguration
            {
                DisplayName = string.IsNullOrWhiteSpace(seedClient.DisplayName) ? seedClient.ClientId : seedClient.DisplayName,
                IdentityId = identityId,
                GrantTypes = seedClient.GrantTypes,
                Scopes = seedClient.Scopes
            };

            await mediator.SendAsync(new RegisterClient(Guid.NewGuid(), seedClient.ClientId, seedClient.ClientType, seedClient.ApplicationType, seedClient.ConsentType, configuration, systemTenantId, "system")
            {
                SecretHash = string.IsNullOrEmpty(seedClient.Secret) ? [] : hashingService.HashPassword(seedClient.Secret),
                RedirectUris = seedClient.RedirectUris,
                PostLogoutRedirectUris = seedClient.PostLogoutRedirectUris
            }, cancellationToken);
        }
    }
}
