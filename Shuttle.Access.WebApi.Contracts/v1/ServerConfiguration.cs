namespace Shuttle.Access.WebApi.Contracts.v1;

public class ServerConfiguration
{
    public bool AllowPasswordAuthentication { get; set; }

    /// <summary>
    ///     The issuer of the authorization server, when it is enabled; clients (e.g. the Portal) then sign in with the
    ///     authorization code flow instead of posting credentials.
    /// </summary>
    public string? AuthorizationServerIssuer { get; set; }
    public Guid SystemTenantId { get; set; }
    public string Version { get; set; } = string.Empty;
}