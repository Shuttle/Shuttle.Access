namespace Shuttle.Access;

/// <summary>
///     Produces and verifies salted, slow password (and secret) hashes.
/// </summary>
/// <remarks>
///     The hash is self-describing, so it may be stored in the existing `byte[] PasswordHash` event and message
///     properties: a legacy, unsalted SHA-256 value (exactly 32 bytes) is still recognised, and verifying one reports
///     <see cref="PasswordVerificationResult.SuccessRehashNeeded" /> so that it may be replaced.
/// </remarks>
public interface IPasswordHasher
{
    byte[] Hash(string password);
    PasswordVerificationResult Verify(byte[] passwordHash, string password);
}
