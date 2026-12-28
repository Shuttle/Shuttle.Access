namespace Shuttle.Access.Application;

/// <summary>
///     Reviews emergency access that has ended.
/// </summary>
public class ReviewEmergencyTenantAccess(Guid id, Guid applicationIdentityId, Guid identityId, EmergencyAccessReviewOutcome outcome, string notes, Guid auditTenantId, string auditIdentityName)
    : TenantAccessGrantMessage(id, applicationIdentityId, identityId, auditTenantId, auditIdentityName)
{
    public EmergencyAccessReviewOutcome Outcome { get; } = outcome;
    public string Notes { get; } = notes;
}
