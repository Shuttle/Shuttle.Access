namespace Shuttle.Access.Events.TenantAccessGrant.v1;

public class Reviewed
{
    public EmergencyAccessReviewOutcome Outcome { get; set; }
    public string Notes { get; set; } = string.Empty;
    public DateTimeOffset ReviewedAt { get; set; }
    public Guid ReviewedByIdentityId { get; set; }
    public string ReviewedBy { get; set; } = string.Empty;
}
