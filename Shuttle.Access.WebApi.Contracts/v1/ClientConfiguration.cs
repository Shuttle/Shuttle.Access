namespace Shuttle.Access.WebApi.Contracts.v1;

public class ClientConfiguration
{
    public string DisplayName { get; set; } = string.Empty;
    public List<string> GrantTypes { get; set; } = [];
    public Guid? IdentityId { get; set; }
    public string JsonWebKeySet { get; set; } = string.Empty;
    public List<string> Scopes { get; set; } = [];
}
