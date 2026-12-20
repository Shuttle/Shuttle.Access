using Shuttle.Contract;

namespace Shuttle.Access.Application;

public class RemoveIdentityExternalLogin(Guid id, IdentitySignInMethods method, string provider, string subject, Guid auditTenantId, string auditIdentityName)
    : IAuditInformation
{
    public Guid Id { get; } = Guard.AgainstEmpty(id);
    public IdentitySignInMethods Method { get; } = method;
    public string Provider { get; } = Guard.AgainstEmpty(provider);
    public string Subject { get; } = Guard.AgainstEmpty(subject);
    public Guid AuditTenantId { get; } = Guard.AgainstEmpty(auditTenantId);
    public string AuditIdentityName { get; } = Guard.AgainstEmpty(auditIdentityName);
}
