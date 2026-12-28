namespace Shuttle.Access.WebApi.Contracts.v1;

/// <summary>
///     The scopes of one application.  They belong to the identity that registers them first.
/// </summary>
public class RegisterTenantAccessScopes
{
    public List<TenantAccessScope> Scopes { get; set; } = [];
}
