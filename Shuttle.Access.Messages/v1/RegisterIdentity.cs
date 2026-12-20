namespace Shuttle.Access.Messages.v1;

public class RegisterIdentity : AuditMessage
{
    public Guid Id { get; set; }
    public bool Activated { get; set; }
    public string Description { get; set; } = string.Empty;
    [Obsolete("A generated password is never persisted or published; the value is ignored.")]
    public string GeneratedPassword { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    [Obsolete("Plaintext passwords must not be sent on the bus; set 'PasswordHash' instead.  The value is ignored.")]
    public string Password { get; set; } = string.Empty;
    public byte[] PasswordHash { get; set; } = [];
    public string RegisteredBy { get; set; } = string.Empty;
    public List<Guid> RoleIds { get; set; } = [];
    public List<Guid> TenantIds { get; set; } = [];

    /// <summary>
    ///     The `IdentitySignInMethods` flags (1 = Password, 2 = OAuth, 4 = OpenId); null allows `OAuth` and `OpenId` only
    ///     (`Identity.DefaultSignInMethods`), so a registration with a password has to include `Password`.
    /// </summary>
    public int? SignInMethods { get; set; }

    /// <summary>
    ///     The account at an upstream provider by which the identity signed in, to be linked to it on registration.
    /// </summary>
    public IdentityExternalLogin? ExternalLogin { get; set; }
}