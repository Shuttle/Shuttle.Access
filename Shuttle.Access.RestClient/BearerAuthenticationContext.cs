using Shuttle.Contract;

namespace Shuttle.Access.RestClient;

public class BearerAuthenticationContext(string bearer, DateTimeOffset? expiresAt = null)
{
    public string Bearer { get; } = Guard.AgainstEmpty(bearer);

    /// <summary>
    ///     When set, the token is reused for every request until shortly before it expires; when `null`, a token is
    ///     requested for each request.  Leave it `null` when the token depends on the request.
    /// </summary>
    public DateTimeOffset? ExpiresAt { get; } = expiresAt;
}