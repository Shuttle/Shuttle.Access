using Shuttle.Extensions.Options;

namespace Shuttle.Access.AspNetCore;

public class AccessAuthorizationOptions
{
    public const string SectionName = "Shuttle:Access:Authorization";

    public AsyncEvent<AuthorizationHeaderAvailableEventArgs> AuthorizationHeaderAvailable { get; set; } = new();

    /// <summary>
    ///     The address of the Shuttle.Access web API, which resolves the caller's session.  Required by the default
    ///     <see cref="DelegatedSessionResolver" />; the Shuttle.Access web API itself resolves sessions directly and
    ///     therefore leaves this empty.
    /// </summary>
    public string BaseAddress { get; set; } = string.Empty;

    /// <summary>
    ///     The audience a locally validated access token has to carry (<see cref="AccessTokenValidation.Local" />).
    /// </summary>
    public string Audience { get; set; } = "shuttle-access";

    public string Realm { get; set; } = "API";

    /// <summary>
    ///     Whether the discovery document and key set have to be retrieved over `https`
    ///     (<see cref="AccessTokenValidation.Local" />).  Only switch this off for local development.
    /// </summary>
    public bool RequireHttpsMetadata { get; set; } = true;

    /// <summary>
    ///     How long a session whose token has been revoked (its session deleted) keeps being refused; tokens of the
    ///     session are refused for at least as long as access tokens live (at most an hour, by default 10 minutes).
    /// </summary>
    public TimeSpan RevokedSessionRetention { get; set; } = TimeSpan.FromHours(1);

    /// <summary>
    ///     How long a session (with its permissions) is cached.  The cache is evicted as soon as a session change is
    ///     published (see `AddAccessSessionCacheInvalidation`), so this is only a safety net for a missed message.
    /// </summary>
    public TimeSpan SessionCacheDuration { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    ///     How a bearer token issued by the Shuttle.Access authorization server is validated:
    ///     <see cref="AccessTokenValidation.Delegated" /> (the default) forwards it to the Shuttle.Access web API,
    ///     <see cref="AccessTokenValidation.Local" /> validates it in-process.
    /// </summary>
    public AccessTokenValidation TokenValidation { get; set; } = AccessTokenValidation.Delegated;
    public AsyncEvent<SessionAvailableEventArgs> SessionAvailable { get; set; } = new();
    public AsyncEvent<SessionUnavailableEventArgs> SessionUnavailable { get; set; } = new();
}
