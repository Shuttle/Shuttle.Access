namespace Shuttle.Access.WebApi;

/// <summary>
///     Registers an authenticator app: a new shared secret (with its QR code), confirmed with a first code.
/// </summary>
public interface IAuthenticatorEnrolmentService
{
    /// <summary>
    ///     A new secret for <paramref name="accountName" /> (the identity name shown in the app).
    /// </summary>
    Contracts.v1.AuthenticatorSetup Begin(string accountName);

    /// <summary>
    ///     The secret of the setup token and the time step of <paramref name="code" />, when the token is valid for
    ///     <paramref name="accountName" /> and the code matches; otherwise null.
    /// </summary>
    (byte[] Secret, long TimeStep)? Complete(string setupToken, string accountName, string code);

    /// <summary>
    ///     The setup of a token that is still valid, e.g. to show the QR code again after a wrong code; otherwise null.
    /// </summary>
    Contracts.v1.AuthenticatorSetup? Resume(string setupToken, string accountName);
}
