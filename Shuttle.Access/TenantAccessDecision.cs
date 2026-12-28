namespace Shuttle.Access;

/// <param name="LogId">The id of the entry in the access log.</param>
/// <param name="Outcome">Whether the access may take place.</param>
/// <param name="TenantAccessGrantId">The grant that gives the access, if there is one.</param>
public record TenantAccessDecision(Guid LogId, TenantAccessOutcome Outcome, Guid? TenantAccessGrantId)
{
    public bool IsAllowed => Outcome is TenantAccessOutcome.Allowed or TenantAccessOutcome.AllowedWithoutGrant;
}
