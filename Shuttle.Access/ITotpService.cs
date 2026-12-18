namespace Shuttle.Access;

/// <summary>
///     Time-based one-time passwords (RFC 6238: HMAC-SHA1, 6 digits, 30-second time steps), as used by authenticator
///     apps.
/// </summary>
public interface ITotpService
{
    /// <summary>
    ///     The code for the given time step (for tests and diagnostics).
    /// </summary>
    string GetCode(byte[] secret, long timeStep);

    long GetTimeStep(DateTimeOffset at);

    /// <summary>
    ///     The time step of the matching code within the tolerance, after <paramref name="lastUsedTimeStep" />, or null.
    /// </summary>
    long? Verify(byte[] secret, string code, long lastUsedTimeStep);
}
