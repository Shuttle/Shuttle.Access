namespace Shuttle.Access.Messages.v1;

public class IdentitySignInMethodsSet
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;

    /// <summary>
    ///     The `IdentitySignInMethods` flags: 1 = Password, 2 = OAuth, 4 = OpenId.
    /// </summary>
    public int SignInMethods { get; set; }
}
