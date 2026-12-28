using Shuttle.Contract;

namespace Shuttle.Access.Application;

/// <summary>
///     The application has sent the alert that a review is overdue.  Nobody decides on this, so there is no person.
/// </summary>
public class RecordTenantAccessReviewAlert(Guid id, Guid applicationIdentityId, Guid auditTenantId, string auditIdentityName)
    : IAuditInformation
{
    public Guid Id { get; } = Guard.AgainstEmpty(id);
    public Guid ApplicationIdentityId { get; } = Guard.AgainstEmpty(applicationIdentityId);
    public Guid AuditTenantId { get; } = Guard.AgainstEmpty(auditTenantId);
    public string AuditIdentityName { get; } = Guard.AgainstEmpty(auditIdentityName);
}
