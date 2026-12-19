namespace Shuttle.Access.WebApi.Contracts.v1;

public class RegisterIdentity
{
    public Guid? Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public bool Activated { get; set; }
    public List<Guid> RoleIds { get; set; } = [];
    public List<Guid> TenantIds { get; set; } = [];

    /// <summary>
    ///     The `IdentitySignInMethods` flags (1 = Password, 2 = OAuth, 4 = OpenId); null allows `OAuth` and `OpenId` only
    ///     (`Identity.DefaultSignInMethods`), so a registration with a password has to include `Password`.
    /// </summary>
    public int? SignInMethods { get; set; }
}