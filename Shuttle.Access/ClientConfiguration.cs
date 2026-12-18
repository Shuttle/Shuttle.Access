namespace Shuttle.Access;

/// <summary>
///     The editable configuration of a <see cref="Client" />.  The client id, client type and application type are fixed
///     when the client is registered; credentials (secret) and status are set separately.
/// </summary>
public class ClientConfiguration
{
    public string DisplayName { get; set; } = string.Empty;
    public List<string> GrantTypes { get; set; } = [];

    /// <summary>
    ///     The identity a client acts as when it uses the `client_credentials` grant type: its permissions come from that
    ///     identity's roles.
    /// </summary>
    public Guid? IdentityId { get; set; }

    /// <summary>
    ///     The JSON Web Key Set (public keys only) used for `private_key_jwt` client authentication.
    /// </summary>
    public string JsonWebKeySet { get; set; } = string.Empty;

    public List<string> Scopes { get; set; } = [];
}
