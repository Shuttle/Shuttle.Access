using Shuttle.Extensions.Options;

namespace Shuttle.Access;

public class AccessOptions
{
    public const string SectionName = "Shuttle:Access";
    public Guid SystemTenantId { get; set; } = new("c3ee3908-716b-48df-abda-33b49e09be97");
    public string SystemTenantName { get; set; } = "System";
    public string SystemAdministratorIdentityName { get; set; } = "shuttle-admin";
    public string SystemAdministratorPassword { get; set; } = "shuttle-admin";

    public ClientRegistrationOptions ClientRegistration { get; set; } = new();

    public TimeSpan SessionDuration { get; set; } = TimeSpan.FromHours(8);
    public TimeSpan SessionRenewalTolerance { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    ///     PBKDF2-HMAC-SHA512 iteration count used for new password hashes.  Hashes produced with fewer iterations (or
    ///     legacy unsalted SHA-256 hashes) are replaced on the next successful sign-in.
    /// </summary>
    public int PasswordHashIterations { get; set; } = 210_000;

    /// <summary>
    ///     Number of consecutive failed password sign-ins after which the identity name is locked out.
    /// </summary>
    public int SignInMaxFailedAttempts { get; set; } = 5;

    /// <summary>
    ///     How long an identity name stays locked out once <see cref="SignInMaxFailedAttempts" /> is reached.
    /// </summary>
    public TimeSpan SignInLockoutDuration { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    ///     Multi-factor authentication with an authenticator app (TOTP) for the password sign-in.
    /// </summary>
    public MfaOptions Mfa { get; set; } = new();

    public AsyncEvent<AuthenticationEventArgs> Authenticated { get; set; } = new();
    public AsyncEvent<AuthenticationEventArgs> AuthenticationUnknownIdentity { get; set; } = new();
    public AsyncEvent<AuthenticationEventArgs> AuthenticationFailed { get; set; } = new();
}

public class MfaOptions
{
    /// <summary>
    ///     The issuer shown in the authenticator app, e.g. "Shuttle Access (Production)".
    /// </summary>
    public string Issuer { get; set; } = "Shuttle Access";

    /// <summary>
    ///     The number of single-use recovery codes issued when an authenticator is registered.
    /// </summary>
    public int RecoveryCodeCount { get; set; } = 10;

    /// <summary>
    ///     Requires a second factor for every password sign-in: an identity without an authenticator has to register one
    ///     right after its password is verified.  Sign-ins through an upstream OAuth provider are left to that provider.
    /// </summary>
    public bool Required { get; set; }

    /// <summary>
    ///     The number of 30-second time steps before and after the current one whose codes are accepted, for clock drift.
    /// </summary>
    public int TimeStepTolerance { get; set; } = 1;
}
