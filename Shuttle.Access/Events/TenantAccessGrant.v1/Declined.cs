namespace Shuttle.Access.Events.TenantAccessGrant.v1;

public class Declined
{
    public DateTimeOffset DeclinedAt { get; set; }
    public Guid DeclinedByIdentityId { get; set; }
    public string DeclinedBy { get; set; } = string.Empty;
}
