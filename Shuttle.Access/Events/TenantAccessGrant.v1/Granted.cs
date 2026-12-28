namespace Shuttle.Access.Events.TenantAccessGrant.v1;

/// <summary>
///     Contains everything that has been granted, since it may be less than what was requested, or not have been requested at
///     all.
/// </summary>
public class Granted
{
    public Guid TenantId { get; set; }
    public TenantAccessGrantType Type { get; set; }
    public string Application { get; set; } = string.Empty;
    public string TicketReference { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public List<string> Scopes { get; set; } = [];
    public bool IsWriteAllowed { get; set; }
    public int DurationHours { get; set; }
    public DateTimeOffset GrantedAt { get; set; }
    public Guid GrantedByIdentityId { get; set; }
    public string GrantedBy { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }

    // only for emergency access
    public EmergencyAccessCategory? Category { get; set; }
    public string LegalBasis { get; set; } = string.Empty;
    public string LegalBasisConfirmedBy { get; set; } = string.Empty;
    public int ReviewWorkingDays { get; set; }
    public DateTimeOffset? ReviewDueAt { get; set; }

    /// <summary>
    ///     Whoever made the request has started the access without the approval of someone else.
    /// </summary>
    public bool IsUnapproved { get; set; }
}
