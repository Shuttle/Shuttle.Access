namespace Shuttle.Access.Events.TenantAccessGrant.v1;

public class Requested
{
    public Guid TenantId { get; set; }
    public TenantAccessGrantType Type { get; set; }
    public string Application { get; set; } = string.Empty;
    public string TicketReference { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public List<string> Scopes { get; set; } = [];
    public bool IsWriteAllowed { get; set; }
    public int DurationHours { get; set; }
    public DateTimeOffset RequestedAt { get; set; }
    public Guid RequestedByIdentityId { get; set; }
    public string RequestedBy { get; set; } = string.Empty;
    public DateTimeOffset LapsesAt { get; set; }

    // only for emergency access; the tenant is not notified when there is a legal basis for that
    public EmergencyAccessCategory? Category { get; set; }
    public string LegalBasis { get; set; } = string.Empty;
    public string LegalBasisConfirmedBy { get; set; } = string.Empty;
}
