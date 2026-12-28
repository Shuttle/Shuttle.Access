namespace Shuttle.Access.RestClient;

public class BearerAuthenticationInterceptorOptions
{
    /// <summary>
    ///     Obtains the token.  It is invoked for each request, unless the returned context has an
    ///     <see cref="BearerAuthenticationContext.ExpiresAt" />, in which case the token is reused until
    ///     <see cref="AccessClientOptions.RenewToleranceTimeSpan" /> before it expires.
    /// </summary>
    public Func<HttpRequestMessage, IServiceProvider, Task<BearerAuthenticationContext>>? GetBearerAuthenticationContextAsync { get; set; }
    public Guid? TenantId { get; set; }
}