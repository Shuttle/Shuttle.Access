using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Refit;
using Shuttle.Access.RestClient.v1;

namespace Shuttle.Access.RestClient;

public class AccessClient(HttpClient httpClient) : IAccessClient
{
    public const string HttpClientName = "Shuttle.Access.Client";
    public const string TenantIdHeaderName = "Shuttle-Access-Tenant-Id";

    private static readonly RefitSettings RefitSettings = new(new SystemTextJsonContentSerializer(new JsonSerializerOptions(SystemTextJsonContentSerializer.GetDefaultJsonSerializerOptions())
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver()
    }));

    public IClientsApi Clients { get; } = RestService.ForGenerated<IClientsApi>(httpClient, RefitSettings);
    public IOAuthApi OAuth { get; } = RestService.ForGenerated<IOAuthApi>(httpClient, RefitSettings);
    public IIdentitiesApi Identities { get; } = RestService.ForGenerated<IIdentitiesApi>(httpClient, RefitSettings);
    public IPermissionsApi Permissions { get; } = RestService.ForGenerated<IPermissionsApi>(httpClient, RefitSettings);
    public IRolesApi Roles { get; } = RestService.ForGenerated<IRolesApi>(httpClient, RefitSettings);
    public IServerApi Server { get; } = RestService.ForGenerated<IServerApi>(httpClient, RefitSettings);
    public ISessionsApi Sessions { get; } = RestService.ForGenerated<ISessionsApi>(httpClient, RefitSettings);
    public ISubscriptionsApi Subscriptions { get; } = RestService.ForGenerated<ISubscriptionsApi>(httpClient, RefitSettings);
    public ITenantAccessApi TenantAccess { get; } = RestService.ForGenerated<ITenantAccessApi>(httpClient, RefitSettings);
    public ITenantApi Tenants { get; } = RestService.ForGenerated<ITenantApi>(httpClient, RefitSettings);
}
