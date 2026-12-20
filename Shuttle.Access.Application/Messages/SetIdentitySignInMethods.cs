using Shuttle.Contract;

namespace Shuttle.Access.Application;

public class SetIdentitySignInMethods(Guid id, IdentitySignInMethods signInMethods, Guid auditTenantId, string auditIdentityName)
    : IAuditInformation
{
    public Guid Id { get; } = Guard.AgainstEmpty(id);
    public IdentitySignInMethods SignInMethods { get; } = signInMethods;
    public Guid AuditTenantId { get; } = Guard.AgainstEmpty(auditTenantId);
    public string AuditIdentityName { get; } = Guard.AgainstEmpty(auditIdentityName);
}
