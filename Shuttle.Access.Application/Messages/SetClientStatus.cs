using Shuttle.Contract;

namespace Shuttle.Access.Application;

public class SetClientStatus(Guid id, ClientStatus status, Guid auditTenantId, string auditIdentityName)
    : IAuditInformation
{
    public Guid Id { get; } = Guard.AgainstEmpty(id);
    public ClientStatus Status { get; } = Guard.AgainstUndefinedEnum<ClientStatus>(status);
    public Guid AuditTenantId { get; } = Guard.AgainstEmpty(auditTenantId);
    public string AuditIdentityName { get; } = Guard.AgainstEmpty(auditIdentityName);
}
