using Shuttle.Contract;

namespace Shuttle.Access.Application;

public class SetPermissionStatus(Guid id, PermissionStatus status, Guid auditTenantId, string auditIdentityName)
    : IAuditInformation
{
    public Guid Id { get; } = Guard.AgainstEmpty(id);
    public PermissionStatus Status { get; } = Guard.AgainstUndefinedEnum<PermissionStatus>(status);
    public Guid AuditTenantId { get; } = Guard.AgainstEmpty(auditTenantId);
    public string AuditIdentityName { get; } = Guard.AgainstEmpty(auditIdentityName);
}
