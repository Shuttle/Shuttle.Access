using Shuttle.Contract;

namespace Shuttle.Access.Application;

public class RegisterClient(Guid id, string clientId, ClientType clientType, ClientApplicationType applicationType, ClientConsentType consentType, ClientConfiguration configuration, Guid auditTenantId, string auditIdentityName)
    : IAuditInformation
{
    public Guid Id { get; } = Guard.AgainstEmpty(id);
    public string ClientId { get; } = Guard.AgainstEmpty(clientId);
    public ClientType ClientType { get; } = Guard.AgainstUndefinedEnum<ClientType>(clientType);
    public ClientApplicationType ApplicationType { get; } = Guard.AgainstUndefinedEnum<ClientApplicationType>(applicationType);
    public ClientConsentType ConsentType { get; } = Guard.AgainstUndefinedEnum<ClientConsentType>(consentType);
    public ClientConfiguration Configuration { get; } = Guard.AgainstNull(configuration);

    public List<string> PostLogoutRedirectUris { get; set; } = [];
    public List<string> RedirectUris { get; set; } = [];

    /// <summary>
    ///     The secret hashed with <see cref="IHashingService.HashPassword" />; empty when the client has no secret.
    /// </summary>
    public byte[] SecretHash { get; set; } = [];

    public DateTimeOffset? SecretExpiresAt { get; set; }
    public Guid AuditTenantId { get; } = Guard.AgainstEmpty(auditTenantId);
    public string AuditIdentityName { get; } = Guard.AgainstEmpty(auditIdentityName);
}
