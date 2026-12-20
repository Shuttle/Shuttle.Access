namespace Shuttle.Access.Messages.v1;

public class RemoveIdentityExternalLogin : AuditMessage
{
    public Guid Id { get; set; }

    /// <summary>
    ///     The `IdentitySignInMethods` flag of the login: 2 = OAuth, 4 = OpenId.
    /// </summary>
    public int Method { get; set; }

    public string Provider { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
}
