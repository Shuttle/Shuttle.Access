using Refit;

namespace Shuttle.Access.RestClient.v1;

public interface IClientsApi
{
    [Post("/v1/clients/{id}/post-logout-redirect-uris")]
    Task<IApiResponse> AddPostLogoutRedirectUriAsync(Guid id, WebApi.Contracts.v1.AddRedirectUri message, CancellationToken cancellationToken = default);

    [Post("/v1/clients/{id}/redirect-uris")]
    Task<IApiResponse> AddRedirectUriAsync(Guid id, WebApi.Contracts.v1.AddRedirectUri message, CancellationToken cancellationToken = default);

    [Delete("/v1/clients/{id}")]
    Task<IApiResponse> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    [Get("/v1/clients/{id}")]
    Task<IApiResponse<WebApi.Contracts.v1.Client>> GetAsync(Guid id, CancellationToken cancellationToken = default);

    [Post("/v1/clients")]
    Task<IApiResponse<WebApi.Contracts.v1.ClientRegistered>> RegisterAsync(WebApi.Contracts.v1.RegisterClient message, CancellationToken cancellationToken = default);

    [Delete("/v1/clients/{id}/post-logout-redirect-uris")]
    Task<IApiResponse> RemovePostLogoutRedirectUriAsync(Guid id, [Query] string uri, CancellationToken cancellationToken = default);

    [Delete("/v1/clients/{id}/redirect-uris")]
    Task<IApiResponse> RemoveRedirectUriAsync(Guid id, [Query] string uri, CancellationToken cancellationToken = default);

    [Post("/v1/clients/search")]
    Task<IApiResponse<List<WebApi.Contracts.v1.Client>>> SearchAsync(WebApi.Contracts.v1.Client.Specification specification, CancellationToken cancellationToken = default);

    [Put("/v1/clients/{id}/configuration")]
    Task<IApiResponse> SetConfigurationAsync(Guid id, WebApi.Contracts.v1.ClientConfiguration message, CancellationToken cancellationToken = default);

    [Post("/v1/clients/{id}/secret")]
    Task<IApiResponse<WebApi.Contracts.v1.ClientSecret>> SetSecretAsync(Guid id, WebApi.Contracts.v1.SetClientSecret message, CancellationToken cancellationToken = default);

    [Patch("/v1/clients/{id}/status")]
    Task<IApiResponse> SetStatusAsync(Guid id, WebApi.Contracts.v1.SetStatus message, CancellationToken cancellationToken = default);
}
