namespace Shuttle.Access.WebApi.Contracts.v1;

/// <summary>
///     The caller's authenticator app (multi-factor authentication).
/// </summary>
public class Authenticator
{
    public int RecoveryCodesRemaining { get; set; }
    public DateTimeOffset? RegisteredAt { get; set; }

    /// <summary>
    ///     Whether an authenticator may be registered: it is the second factor of the password sign-in, so only an identity
    ///     that may sign in with a password may have one (an upstream provider applies its own).
    /// </summary>
    public bool Available { get; set; }
}

/// <summary>
///     A new shared secret to add to an authenticator app: scan <see cref="QrCodeSvg" /> or enter <see cref="Secret" />,
///     then confirm with a code and <see cref="SetupToken" />.
/// </summary>
public class AuthenticatorSetup
{
    public string Issuer { get; set; } = string.Empty;
    public string AccountName { get; set; } = string.Empty;
    public string QrCodeSvg { get; set; } = string.Empty;
    public string Secret { get; set; } = string.Empty;

    /// <summary>
    ///     Carries the (encrypted) secret to the confirmation; valid for 10 minutes.
    /// </summary>
    public string SetupToken { get; set; } = string.Empty;

    public string Uri { get; set; } = string.Empty;
}

public class RegisterAuthenticator
{
    public string Code { get; set; } = string.Empty;
    public string SetupToken { get; set; } = string.Empty;
}

/// <summary>
///     The current authenticator code (or a recovery code), confirming a change to the authenticator.
/// </summary>
public class AuthenticatorCode
{
    public string Code { get; set; } = string.Empty;
}

/// <summary>
///     Single-use recovery codes, shown only once.
/// </summary>
public class RecoveryCodes
{
    public List<string> Codes { get; set; } = [];
}
