using Shuttle.Contract;

namespace Shuttle.Access.Application;

public class SetTenantStatus(Guid id, TenantStatus status, Guid auditTenantId, string auditIdentityName)
    : IAuditInformation
{
    public Guid Id { get; } = Guard.AgainstEmpty(id);
    public TenantStatus Status { get; } = Guard.AgainstUndefinedEnum<TenantStatus>(status);
    public Guid AuditTenantId { get; } = Guard.AgainstEmpty(auditTenantId);
    public string AuditIdentityName { get; } = Guard.AgainstEmpty(auditIdentityName);
}
