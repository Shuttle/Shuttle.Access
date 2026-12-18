namespace Shuttle.Access;

public enum AuthenticationStatus
{
    Failed = 0,
    Authenticated = 1,

    /// <summary>
    ///     The password is correct, but the identity's authenticator code (or a recovery code) is still required.
    /// </summary>
    SecondFactorRequired = 2,

    /// <summary>
    ///     The password is correct, but a second factor is required and the identity has no authenticator yet.
    /// </summary>
    SecondFactorEnrolmentRequired = 3
}

public class AuthenticationResult(AuthenticationStatus status, string? failureReason = null)
{
    public static readonly AuthenticationResult Failure = new(AuthenticationStatus.Failed);
    public static readonly AuthenticationResult SecondFactorEnrolmentRequired = new(AuthenticationStatus.SecondFactorEnrolmentRequired);
    public static readonly AuthenticationResult SecondFactorRequired = new(AuthenticationStatus.SecondFactorRequired);
    public static readonly AuthenticationResult Success = new(AuthenticationStatus.Authenticated);

    /// <summary>
    ///     Signed in with a password and an authenticator code.
    /// </summary>
    public static readonly AuthenticationResult SuccessWithAuthenticator = new(AuthenticationStatus.Authenticated) { SecondFactor = SecondFactorType.Authenticator };

    /// <summary>
    ///     Signed in with a password and a recovery code.
    /// </summary>
    public static readonly AuthenticationResult SuccessWithRecoveryCode = new(AuthenticationStatus.Authenticated) { SecondFactor = SecondFactorType.RecoveryCode };

    public bool Authenticated => Status == AuthenticationStatus.Authenticated;
    public string? FailureReason { get; } = failureReason;
    public SecondFactorType SecondFactor { get; private init; } = SecondFactorType.None;
    public AuthenticationStatus Status { get; } = status;
}

public enum SecondFactorType
{
    None = 0,
    Authenticator = 1,
    RecoveryCode = 2
}
