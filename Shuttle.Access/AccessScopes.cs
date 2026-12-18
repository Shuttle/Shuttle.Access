namespace Shuttle.Access;

/// <summary>
///     The scopes and resource of the Shuttle.Access authorization server.
/// </summary>
public static class AccessScopes
{
    /// <summary>
    ///     The scope a client requests to call Shuttle.Access (and applications secured by `Shuttle.Access.AspNetCore`).
    /// </summary>
    public const string Access = "access";

    /// <summary>
    ///     The audience (`aud`) of access tokens issued for the <see cref="Access" /> scope.
    /// </summary>
    public const string Resource = "shuttle-access";
}
