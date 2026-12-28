namespace Shuttle.Access.WebApi.Contracts.v1;

public class TenantAccessGrant
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string TenantName { get; set; } = string.Empty;
    public int Type { get; set; }
    public string TypeName { get; set; } = string.Empty;
    public int Status { get; set; }
    public string StatusName { get; set; } = string.Empty;
    public string Application { get; set; } = string.Empty;
    public string TicketReference { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public List<string> Scopes { get; set; } = [];
    public bool IsWriteAllowed { get; set; }
    public int DurationHours { get; set; }
    public DateTimeOffset? RequestedAt { get; set; }
    public string? RequestedBy { get; set; }
    public DateTimeOffset? LapsesAt { get; set; }
    public DateTimeOffset? GrantedAt { get; set; }
    public string? GrantedBy { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset? DeclinedAt { get; set; }
    public string? DeclinedBy { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevokedBy { get; set; }
    public int? Category { get; set; }
    public string? CategoryName { get; set; }
    public bool IsUnapproved { get; set; }

    /// <summary>
    ///     Only available when <see cref="Specification.ShouldIncludeInternal" /> is set, since the tenant may not see it.
    /// </summary>
    public InternalDetails? Internal { get; set; }

    public class InternalDetails
    {
        public bool IsNotificationWithheld { get; set; }
        public string? LegalBasis { get; set; }
        public string? LegalBasisConfirmedBy { get; set; }
        public DateTimeOffset? NotificationReleasedAt { get; set; }
        public string? NotificationReleasedBy { get; set; }
        public DateTimeOffset? ReviewDueAt { get; set; }
        public DateTimeOffset? ReviewAlertedAt { get; set; }
        public DateTimeOffset? ReviewedAt { get; set; }
        public string? ReviewedBy { get; set; }
        public int? ReviewOutcome { get; set; }
        public string? ReviewOutcomeName { get; set; }
        public string? ReviewNotes { get; set; }
    }

    /// <summary>
    ///     Only the grants that are active, and the requests that are waiting for a decision, are returned by default.
    /// </summary>
    public class Specification
    {
        public Guid? TenantId { get; set; }
        public string Application { get; set; } = string.Empty;
        public bool ShouldIncludeInactive { get; set; }

        /// <summary>
        ///     Includes the emergency access that did not take place or that the tenant may not be told about, and the details
        ///     of the review.  It may not be set for anything that is shown to the tenant.
        /// </summary>
        public bool ShouldIncludeInternal { get; set; }

        /// <summary>
        ///     Only the emergency access that has ended, and still has to be reviewed or of which the tenant has not been
        ///     notified yet.  <see cref="ShouldIncludeInternal" /> is required to include the latter.
        /// </summary>
        public bool IsOutstanding { get; set; }

        /// <summary>
        ///     Every grant is returned when the value is 0.
        /// </summary>
        public int MaximumRows { get; set; }
    }
}
