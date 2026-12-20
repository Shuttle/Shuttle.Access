namespace Shuttle.Access.WebApi;

public static class RateLimiting
{
    /// <summary>
    ///     Fixed-window, per client IP address policy applied to the endpoints that accept credentials.  Behind a reverse
    ///     proxy configure forwarded headers so that the client address, not the proxy's, is used.
    /// </summary>
    public const string SignInPolicyName = "sign-in";
}
