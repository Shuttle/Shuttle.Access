using Shuttle.Contract;

namespace Shuttle.Access;

public static class AuthenticationServiceExtensions
{
    extension(IAuthenticationService authenticationService)
    {
        /// <summary>
        ///     Verifies the password only; an identity with an authenticator gets
        ///     <see cref="AuthenticationStatus.SecondFactorRequired" />.
        /// </summary>
        public Task<AuthenticationResult> AuthenticateAsync(string identityName, string password, CancellationToken cancellationToken = default)
        {
            return Guard.AgainstNull(authenticationService).AuthenticateAsync(identityName, password, string.Empty, cancellationToken);
        }
    }
}
