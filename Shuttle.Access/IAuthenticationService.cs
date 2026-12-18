namespace Shuttle.Access;

public interface IAuthenticationService
{
    /// <summary>
    ///     Verifies the password and, for an identity with an authenticator, the <paramref name="oneTimeCode" /> (an
    ///     authenticator code or a recovery code).  Without a code such an identity gets
    ///     <see cref="AuthenticationStatus.SecondFactorRequired" />.
    /// </summary>
    Task<AuthenticationResult> AuthenticateAsync(string identityName, string password, string oneTimeCode, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Verifies only the second factor: the password has been verified in an earlier step (the interactive sign-in),
    ///     or the caller holds a session (changing the authenticator).
    /// </summary>
    Task<AuthenticationResult> VerifySecondFactorAsync(string identityName, string oneTimeCode, CancellationToken cancellationToken = default);
}
