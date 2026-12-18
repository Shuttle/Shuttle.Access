namespace Shuttle.Access.Application;

public enum SessionRequestResult
{
    Forbidden = 0,
    UnknownIdentity = 1,
    Registered = 2,
    Renewed = 3,

    /// <summary>
    ///     The password is correct; the authenticator code (or a recovery code) has to be supplied as well.
    /// </summary>
    SecondFactorRequired = 4,

    /// <summary>
    ///     The password is correct, but a second factor is required and the identity has to register an authenticator
    ///     first (interactive sign-in only).
    /// </summary>
    SecondFactorEnrolmentRequired = 5
}