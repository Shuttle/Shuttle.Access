namespace Shuttle.Access.Messages.v1;

public class RegisterClient : AuditMessage
{
    public int ApplicationType { get; set; }
    public string ClientId { get; set; } = string.Empty;
    public int ClientType { get; set; }
    public ClientConfiguration Configuration { get; set; } = new();
    public int ConsentType { get; set; }
    public Guid Id { get; set; }
    public DateTimeOffset? SecretExpiresAt { get; set; }

    /// <summary>
    ///     The hashed secret; the plaintext secret is never sent.  Empty when the client has no secret.
    /// </summary>
    public byte[] SecretHash { get; set; } = [];
}
