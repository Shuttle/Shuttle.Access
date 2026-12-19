namespace Shuttle.Access.Messages.v1;

public class SetIdentitySignInMethods : AuditMessage
{
    public Guid Id { get; set; }

    /// <summary>
    ///     The `IdentitySignInMethods` flags: 1 = Password, 2 = OAuth, 4 = OpenId.
    /// </summary>
    public int SignInMethods { get; set; }
}
