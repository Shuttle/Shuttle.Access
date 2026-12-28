using Shuttle.Contract;

namespace Shuttle.Access.Query;

public class TenantAccessLog
{
    public Guid Id { get; set; }
    public DateTimeOffset AccessedAt { get; set; }
    public Guid TenantId { get; set; }

    /// <summary>
    ///     Empty when the tenant has been removed.
    /// </summary>
    public string TenantName { get; set; } = string.Empty;

    public string Application { get; set; } = string.Empty;
    public Guid? TenantAccessGrantId { get; set; }
    public string? TicketReference { get; set; }
    public Guid IdentityId { get; set; }
    public string IdentityName { get; set; } = string.Empty;
    public string Operation { get; set; } = string.Empty;
    public string? Scope { get; set; }
    public bool IsWrite { get; set; }
    public TenantAccessOutcome Outcome { get; set; }
    public List<string> FilterNames { get; set; } = [];
    public List<Guid> RecordIds { get; set; } = [];

    /// <summary>
    ///     Not set when the identifiers of the records have not been added.
    /// </summary>
    public int? RecordCount { get; set; }

    /// <summary>
    ///     The most recent entries come first.
    /// </summary>
    public class Specification : Specification<Specification>
    {
        public const int DefaultPageSize = 100;
        public const int MaximumPageSize = 1000;

        public Guid? TenantId { get; private set; }
        public string Application { get; private set; } = string.Empty;
        public Guid? ApplicationIdentityId { get; private set; }
        public Guid? TenantAccessGrantId { get; private set; }
        public Guid? IdentityId { get; private set; }
        public TenantAccessOutcome? Outcome { get; private set; }
        public DateTimeOffset? AccessedAtFromInclusive { get; private set; }
        public DateTimeOffset? AccessedAtToExclusive { get; private set; }
        public bool ShouldIncludeInternal { get; private set; }
        public int PageNumber { get; private set; } = 1;
        public int PageSize { get; private set; } = DefaultPageSize;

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
        ///     Only the entries of the applications whose scopes were registered by the given identity.
        /// </summary>
        public Specification WithApplicationIdentityId(Guid applicationIdentityId)
        {
            ApplicationIdentityId = Guard.AgainstEmpty(applicationIdentityId);

            return this;
        }

        public Specification WithTenantAccessGrantId(Guid tenantAccessGrantId)
        {
            TenantAccessGrantId = Guard.AgainstEmpty(tenantAccessGrantId);

            return this;
        }

        public Specification WithIdentityId(Guid identityId)
        {
            IdentityId = Guard.AgainstEmpty(identityId);

            return this;
        }

        public Specification WithOutcome(TenantAccessOutcome outcome)
        {
            Outcome = outcome;

            return this;
        }

        public Specification WithAccessedAtFromInclusive(DateTimeOffset accessedAtFromInclusive)
        {
            AccessedAtFromInclusive = accessedAtFromInclusive;

            return this;
        }

        public Specification WithAccessedAtToExclusive(DateTimeOffset accessedAtToExclusive)
        {
            AccessedAtToExclusive = accessedAtToExclusive;

            return this;
        }

        /// <summary>
        ///     Includes the emergency access that the tenant may not be told about.  It may not be used for anything that is
        ///     shown to the tenant.
        /// </summary>
        public Specification IncludeInternal()
        {
            ShouldIncludeInternal = true;

            return this;
        }

        /// <param name="pageNumber">The first page is 1.</param>
        /// <param name="pageSize">Between 1 and <see cref="MaximumPageSize" />.</param>
        public Specification WithPage(int pageNumber, int pageSize)
        {
            PageNumber = Math.Max(pageNumber, 1);
            PageSize = Math.Clamp(pageSize, 1, MaximumPageSize);

            return this;
        }
    }
}
