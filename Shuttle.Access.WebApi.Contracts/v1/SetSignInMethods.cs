namespace Shuttle.Access.WebApi.Contracts.v1;

public class SetSignInMethods
{
    /// <summary>
    ///     The `IdentitySignInMethods` flags: 1 = Password, 2 = OAuth, 4 = OpenId.  Without Password the identity's
    ///     authenticator is removed and its password cleared.
    /// </summary>
    public int SignInMethods { get; set; }
}
