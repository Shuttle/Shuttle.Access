namespace Shuttle.Access.Events.Identity.v1;

public class Registered
{
    public bool Activated { get; set; }
    public DateTimeOffset DateRegistered { get; set; }
    public string Description { get; set; } = string.Empty;
    /// <summary>
    ///     No longer written: a generated password is never persisted.  Retained so that historical events still
    ///     deserialize; any value it holds is ignored.
    /// </summary>
    [Obsolete("A generated password is never persisted; the value is ignored.")]
    public string GeneratedPassword { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public byte[] PasswordHash { get; set; } = [];
    public string RegisteredBy { get; set; } = string.Empty;

    /// <summary>
    ///     The ways in which the identity may sign in; null (events written before the value existed) allows
    ///     <see cref="Identity.DefaultSignInMethods" /> (`OAuth` and `OpenId`, not `Password`).
    /// </summary>
    public IdentitySignInMethods? SignInMethods { get; set; }
}