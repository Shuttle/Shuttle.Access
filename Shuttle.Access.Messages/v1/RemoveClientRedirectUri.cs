namespace Shuttle.Access.Messages.v1;

public class RemoveClientRedirectUri : AuditMessage
{
    public Guid Id { get; set; }

    /// <summary>
    ///     1 = SignIn, 2 = PostLogout.
    /// </summary>
    public int Type { get; set; }

    public string Uri { get; set; } = string.Empty;
}
