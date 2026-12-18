namespace Shuttle.Access.WebApi.Contracts.v1;

public class RegisterClient : ClientConfiguration
{
    /// <summary>
    ///     1 = Web, 2 = Native.
    /// </summary>
    public int ApplicationType { get; set; } = 1;

    public string ClientId { get; set; } = string.Empty;

    /// <summary>
    ///     1 = Public, 2 = Confidential.
    /// </summary>
    public int ClientType { get; set; } = 1;

    /// <summary>
    ///     1 = Implicit, 2 = Explicit.
    /// </summary>
    public int ConsentType { get; set; } = 1;

    /// <summary>
    ///     Generates a secret for a confidential client, which is returned once in the response.
    /// </summary>
    public bool GenerateSecret { get; set; }

    public Guid? Id { get; set; }
    public DateTimeOffset? SecretExpiresAt { get; set; }
}
