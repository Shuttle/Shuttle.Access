using Shuttle.Access.RestClient.v1;

namespace Shuttle.Access.RestClient;

public interface IAccessClient
{
    IClientsApi Clients { get; }
    IOAuthApi OAuth { get; }
    IIdentitiesApi Identities { get; }
    IPermissionsApi Permissions { get; }
    IRolesApi Roles { get; }
    IServerApi Server { get; }
    ISessionsApi Sessions { get; }
    ISubscriptionsApi Subscriptions { get; }
    ITenantAccessApi TenantAccess { get; }
    ITenantApi Tenants { get; }
}