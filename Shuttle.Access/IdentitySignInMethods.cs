namespace Shuttle.Access;

/// <summary>
///     The ways in which an identity may sign in.
/// </summary>
[Flags]
public enum IdentitySignInMethods
{
    None = 0,

    /// <summary>
    ///     The identity name and a password (with the authenticator app as a second factor, when registered).
    /// </summary>
    Password = 1,

    /// <summary>
    ///     An upstream OAuth provider (Shuttle.OAuth), through the interactive sign-in or the `oauth` endpoints.
    /// </summary>
    OAuth = 2,

    /// <summary>
    ///     A JSON Web Token issued by one of the configured OpenID Connect issuers.
    /// </summary>
    OpenId = 4,

    All = Password | OAuth | OpenId
}

public static class IdentitySignInMethodsExtensions
{
    extension(IdentitySignInMethods signInMethods)
    {
        /// <summary>
        ///     Whether every method in <paramref name="method" /> is included; `None` is never allowed.
        /// </summary>
        public bool Allows(IdentitySignInMethods method)
        {
            return method != IdentitySignInMethods.None && (signInMethods & method) == method;
        }

        /// <summary>
        ///     Whether the value holds only known methods, and at least one.
        /// </summary>
        public bool IsValid()
        {
            return signInMethods != IdentitySignInMethods.None && (signInMethods & ~IdentitySignInMethods.All) == 0;
        }

        /// <summary>
        ///     Whether the value is exactly one of the methods by which an external login is linked.
        /// </summary>
        public bool IsExternal()
        {
            return signInMethods is IdentitySignInMethods.OAuth or IdentitySignInMethods.OpenId;
        }
    }
}
