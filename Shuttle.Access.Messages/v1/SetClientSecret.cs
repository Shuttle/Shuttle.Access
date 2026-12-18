namespace Shuttle.Access.Messages.v1;

public class SetClientSecret : AuditMessage
{
    public DateTimeOffset? ExpiresAt { get; set; }
    public Guid Id { get; set; }

    /// <summary>
    ///     The hashed secret; the plaintext secret is never sent.
    /// </summary>
    public byte[] SecretHash { get; set; } = [];
}
