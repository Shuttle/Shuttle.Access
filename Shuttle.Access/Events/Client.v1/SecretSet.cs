namespace Shuttle.Access.Events.Client.v1;

public class SecretSet
{
    public DateTimeOffset SetAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }

    /// <summary>
    ///     The secret hashed with <see cref="IHashingService.HashPassword" />: the plaintext secret is never stored.
    /// </summary>
    public byte[] SecretHash { get; set; } = [];
}
