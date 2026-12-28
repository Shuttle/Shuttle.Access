using Shuttle.Contract;

namespace Shuttle.Access.Application;

/// <summary>
///     Asks for access that cannot wait for the tenant.
/// </summary>
public class RequestEmergencyTenantAccess(Guid id, Guid applicationIdentityId, Guid identityId, Guid tenantId, TenantAccessDetails details, EmergencyAccessCategory category, string? legalBasis, string? legalBasisConfirmedBy, Guid auditTenantId, string auditIdentityName)
    : TenantAccessGrantMessage(id, applicationIdentityId, identityId, auditTenantId, auditIdentityName)
{
    public Guid TenantId { get; } = tenantId;
    public TenantAccessDetails Details { get; } = Guard.AgainstNull(details);
    public EmergencyAccessCategory Category { get; } = category;
    public string? LegalBasis { get; } = legalBasis;
    public string? LegalBasisConfirmedBy { get; } = legalBasisConfirmedBy;
}
