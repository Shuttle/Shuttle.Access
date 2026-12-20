using Microsoft.Extensions.Logging;

namespace Shuttle.Access;

public static class LogMessage
{
    private static readonly Action<ILogger, string, string, Exception?> SessionUnavailableDelegate =
        LoggerMessage.Define<string, string>(LogLevel.Debug, new(1000, nameof(SessionUnavailable)), "Could not find a '{IdentifierType}' session for '{Identifier}'.");

    private static readonly Action<ILogger, string, bool, Exception?> SessionAvailableDelegate =
        LoggerMessage.Define<string, bool>(LogLevel.Debug, new(1001, nameof(SessionAvailable)), "Found a session for '{IdentifierName}'.  Cache hit = {CacheHit}.");

    private static readonly Action<ILogger, string, Exception?> SignInLockedOutDelegate =
        LoggerMessage.Define<string>(LogLevel.Warning, new(1002, nameof(SignInLockedOut)), "Password sign-in refused for '{IdentityName}': the identity name is locked out after repeated failures.");

    private static readonly Action<ILogger, string, Exception?> PasswordRehashedDelegate =
        LoggerMessage.Define<string>(LogLevel.Information, new(1003, nameof(PasswordRehashed)), "The password hash of identity '{IdentityName}' has been upgraded.");

    private static readonly Action<ILogger, string, string, Exception?> PasswordRehashFailedDelegate =
        LoggerMessage.Define<string, string>(LogLevel.Warning, new(1004, nameof(PasswordRehashFailed)), "The password hash of identity '{IdentityName}' could not be upgraded and will be retried on a later sign-in: {Reason}");

    private static readonly Action<ILogger, string, string, Exception?> SecondFactorNotRecordedDelegate =
        LoggerMessage.Define<string, string>(LogLevel.Warning, new(1010, nameof(SecondFactorNotRecorded)), "The second factor of identity '{IdentityName}' could not be recorded, so the sign-in is refused: {Reason}");

    private static readonly Action<ILogger, string, string, Exception?> AuthenticatorSecretUnavailableDelegate =
        LoggerMessage.Define<string, string>(LogLevel.Error, new(1011, nameof(AuthenticatorSecretUnavailable)), "The authenticator secret of identity '{IdentityName}' cannot be decrypted (has the Data Protection key ring been lost?); only recovery codes can be used: {Reason}");

    public static void SecondFactorNotRecorded(ILogger logger, string identityName, string reason) =>
        SecondFactorNotRecordedDelegate(logger, identityName, reason, null);

    public static void AuthenticatorSecretUnavailable(ILogger logger, string identityName, string reason) =>
        AuthenticatorSecretUnavailableDelegate(logger, identityName, reason, null);

    public static void SignInLockedOut(ILogger logger, string identityName) =>
        SignInLockedOutDelegate(logger, identityName, null);

    public static void PasswordRehashed(ILogger logger, string identityName) =>
        PasswordRehashedDelegate(logger, identityName, null);

    public static void PasswordRehashFailed(ILogger logger, string identityName, string reason) =>
        PasswordRehashFailedDelegate(logger, identityName, reason, null);

    public static void SessionUnavailable(ILogger logger, string identifierType, string identifier) =>
        SessionUnavailableDelegate(logger, identifierType, identifier, null);

    public static void SessionAvailable(ILogger logger, string identifierName, bool cacheHit) =>
        SessionAvailableDelegate(logger, identifierName, cacheHit, null);
}
