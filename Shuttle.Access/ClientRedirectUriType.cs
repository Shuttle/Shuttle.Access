namespace Shuttle.Access;

public enum ClientRedirectUriType
{
    /// <summary>
    ///     A URI the authorization server may redirect to once the user has signed in.
    /// </summary>
    SignIn = 1,

    /// <summary>
    ///     A URI the authorization server may redirect to once the user has signed out.
    /// </summary>
    PostLogout = 2
}
