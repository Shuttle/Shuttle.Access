using Shuttle.Contract;

namespace Shuttle.Access.Query;

public class TenantAccessGrant
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }

    /// <summary>
    ///     Empty when the tenant has been removed.
    /// </summary>
    public string TenantName { get; set; } = string.Empty;

    public TenantAccessGrantType Type { get; set; }
    public TenantAccessGrantStatus Status { get; set; }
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
    public EmergencyAccessCategory? Category { get; set; }
    public bool IsUnapproved { get; set; }

    /// <summary>
    ///     Only available when <see cref="Specification.IncludeInternal" /> has been called, since the tenant may not see it.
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
        public EmergencyAccessReviewOutcome? ReviewOutcome { get; set; }
        public string? ReviewNotes { get; set; }
    }

    /// <summary>
    ///     Only the grants that are active, and the requests that are waiting for a decision, are returned unless
    ///     <see cref="IncludeInactive" /> or <see cref="WithOutstanding" /> is called.
    /// </summary>
    public class Specification : Specification<Specification>
    {
        public Guid? TenantId { get; private set; }
        public Guid? ApplicationIdentityId { get; private set; }
        public string Application { get; private set; } = string.Empty;
        public bool ShouldIncludeInactive { get; private set; }
        public bool ShouldIncludeInternal { get; private set; }
        public bool IsOutstanding { get; private set; }

        public Specification WithTenantId(Guid tenantId)
        {
            TenantId = Guard.AgainstEmpty(tenantId);

            return this;
        }

        public Specification WithApplication(string application)
        {
            Application = Guard.AgainstEmpty(application);

            return this;
        }

        /// <summary>
        ///     Only the grants for the applications whose scopes were registered by the given identity.
        /// </summary>
        public Specification WithApplicationIdentityId(Guid applicationIdentityId)
        {
            ApplicationIdentityId = Guard.AgainstEmpty(applicationIdentityId);

            return this;
        }

        public Specification IncludeInactive()
        {
            ShouldIncludeInactive = true;

            return this;
        }

        /// <summary>
        ///     Includes the emergency access that did not take place or that the tenant may not be told about, and the details
        ///     of the review.  It may not be used for anything that is shown to the tenant.
        /// </summary>
        public Specification IncludeInternal()
        {
            ShouldIncludeInternal = true;

            return this;
        }

        /// <summary>
        ///     Only the emergency access that has ended, and still has to be reviewed or of which the tenant has not been
        ///     notified yet.
        /// </summary>
        public Specification WithOutstanding()
        {
            IsOutstanding = true;

            return this;
        }
    }
}
