namespace Shuttle.Access.WebApi.Contracts.v1;

public class ClientRegistered
{
    public Guid Id { get; set; }

    /// <summary>
    ///     The generated secret, when one was requested.  It is returned only this once and cannot be retrieved later.
    /// </summary>
    public string Secret { get; set; } = string.Empty;

    public DateTimeOffset? SecretExpiresAt { get; set; }
}
