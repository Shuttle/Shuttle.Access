using Refit;

namespace Shuttle.Access.RestClient.v1;

/// <summary>
///     Has events of Shuttle.Access sent to the inbox of an application, which can therefore use its own subscription store
///     for its own events.
/// </summary>
public interface ISubscriptionsApi
{
    [Delete("/v1/subscriptions/{id}")]
    Task<IApiResponse> DeleteAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Adds to what has been registered already, so it can be repeated each time that the application starts.
    /// </summary>
    [Post("/v1/subscriptions")]
    Task<IApiResponse> RegisterAsync(WebApi.Contracts.v1.RegisterSubscriptions message, CancellationToken cancellationToken = default);

    [Post("/v1/subscriptions/search")]
    Task<IApiResponse<List<WebApi.Contracts.v1.Subscription>>> SearchAsync(WebApi.Contracts.v1.Subscription.Specification specification, CancellationToken cancellationToken = default);
}
