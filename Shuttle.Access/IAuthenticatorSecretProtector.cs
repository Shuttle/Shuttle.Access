namespace Shuttle.Access;

/// <summary>
///     Encrypts an authenticator's shared secret before it is stored in the identity's event stream.
/// </summary>
public interface IAuthenticatorSecretProtector
{
    string Protect(byte[] secret);
    byte[] Unprotect(string protectedSecret);
}
