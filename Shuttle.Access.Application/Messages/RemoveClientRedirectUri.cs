using Shuttle.Contract;

namespace Shuttle.Access.Application;

public class RemoveClientRedirectUri(Guid id, ClientRedirectUriType type, string uri, Guid auditTenantId, string auditIdentityName)
    : IAuditInformation
{
    public Guid Id { get; } = Guard.AgainstEmpty(id);
    public ClientRedirectUriType Type { get; } = Guard.AgainstUndefinedEnum<ClientRedirectUriType>(type);
    public string Uri { get; } = Guard.AgainstEmpty(uri);
    public Guid AuditTenantId { get; } = Guard.AgainstEmpty(auditTenantId);
    public string AuditIdentityName { get; } = Guard.AgainstEmpty(auditIdentityName);
}
