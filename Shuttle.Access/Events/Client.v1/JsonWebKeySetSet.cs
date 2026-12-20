namespace Shuttle.Access.Events.Client.v1;

public class JsonWebKeySetSet
{
    /// <summary>
    ///     The JSON Web Key Set (public keys only) used for `private_key_jwt` client authentication; empty to clear it.
    /// </summary>
    public string JsonWebKeySet { get; set; } = string.Empty;
}
