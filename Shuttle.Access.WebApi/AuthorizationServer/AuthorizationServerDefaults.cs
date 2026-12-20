namespace Shuttle.Access.WebApi;

public static class AuthorizationServerDefaults
{
    /// <summary>
    ///     The cookie scheme that remembers the interactive sign-in on the issuer's origin.
    /// </summary>
    public const string SignInScheme = "Shuttle.Access.SignIn";

    /// <summary>
    ///     The application name of the session token registered by the interactive sign-in, which keeps it apart from
    ///     the session tokens of other applications (e.g. the `Access` token used by session-token callers).
    /// </summary>
    public const string SignInApplication = "Shuttle.Access.SignIn";

    /// <summary>
    ///     The claim holding the Shuttle.Access session id, linking a token (and the sign-in cookie) to its session.
    /// </summary>
    public const string SessionIdClaim = "sid";

    /// <summary>
    ///     The claim holding the upstream (OAuth) provider used to sign in, if any.
    /// </summary>
    public const string IdentityProviderClaim = "idp";

    public const string SignInPath = "/signin";
    public const string ConsentPath = "/consent";
    public const string SignOutPath = "/signout";
}
