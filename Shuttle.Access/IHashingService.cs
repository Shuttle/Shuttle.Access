namespace Shuttle.Access;

public interface IHashingService
{
    /// <summary>
    ///     Produces a salted, slow, self-describing password (or secret) hash that may be stored in the existing
    ///     `byte[] PasswordHash` event and message properties.
    /// </summary>
    byte[] HashPassword(string password);

    /// <summary>
    ///     A fast, unsalted SHA-256 hash.  Use it only for high-entropy values, such as session tokens, never for
    ///     passwords.
    /// </summary>
    byte[] Sha256(string value);

    /// <summary>
    ///     Verifies a password against a hash produced by <see cref="HashPassword" />.  A legacy, unsalted SHA-256
    ///     password hash (exactly 32 bytes) is still recognised and reports
    ///     <see cref="PasswordVerificationResult.SuccessRehashNeeded" /> so that it may be replaced.
    /// </summary>
    PasswordVerificationResult VerifyPassword(byte[] passwordHash, string password);
}
