using System.Security.Authentication;
using Microsoft.Extensions.Options;
using Shuttle.Contract;

namespace Shuttle.Access.RestClient;

public class BearerAuthenticationInterceptor(IOptions<BearerAuthenticationInterceptorOptions> bearerAuthenticationInterceptorOptions, IServiceProvider serviceProvider, IOptions<AccessClientOptions> accessClientOptions, TimeProvider? timeProvider = null)
    : IAuthenticationInterceptor
{
    private readonly BearerAuthenticationInterceptorOptions _bearerAuthenticationInterceptorOptions = Guard.AgainstNull(Guard.AgainstNull(bearerAuthenticationInterceptorOptions).Value);
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly IServiceProvider _serviceProvider = Guard.AgainstNull(serviceProvider);
    private BearerAuthenticationContext? _authenticationContext;

    public async Task ConfigureAsync(HttpRequestMessage httpRequestMessage, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(httpRequestMessage);

        await _lock.WaitAsync(cancellationToken);

        try
        {
            if (_bearerAuthenticationInterceptorOptions.TenantId.HasValue)
            {
                httpRequestMessage.Headers.Add(AccessClient.TenantIdHeaderName, $"{_bearerAuthenticationInterceptorOptions.TenantId.Value:D}");
            }

            if (_authenticationContext?.ExpiresAt > (timeProvider ?? TimeProvider.System).GetUtcNow().Add(accessClientOptions.Value.RenewToleranceTimeSpan))
            {
                httpRequestMessage.Headers.Authorization = new("Bearer", _authenticationContext.Bearer);

                return;
            }

            BearerAuthenticationContext? authenticationContext = null;

            if (_bearerAuthenticationInterceptorOptions.GetBearerAuthenticationContextAsync != null)
            {
                authenticationContext = await _bearerAuthenticationInterceptorOptions.GetBearerAuthenticationContextAsync.Invoke(httpRequestMessage, _serviceProvider);
            }

            if (authenticationContext == null)
            {
                throw new AuthenticationException(Resources.BearerAuthenticationContextException);
            }

            // without an expiry the token may only be used for this request
            _authenticationContext = authenticationContext.ExpiresAt.HasValue ? authenticationContext : null;

            httpRequestMessage.Headers.Authorization = new("Bearer", authenticationContext.Bearer);
        }
        finally
        {
            _lock.Release();
        }
    }
}
