namespace Shuttle.Access.WebApi.Contracts.v1;

public class ClientSecret
{
    public DateTimeOffset? ExpiresAt { get; set; }

    /// <summary>
    ///     The generated secret.  It is returned only this once and cannot be retrieved later.
    /// </summary>
    public string Secret { get; set; } = string.Empty;
}
