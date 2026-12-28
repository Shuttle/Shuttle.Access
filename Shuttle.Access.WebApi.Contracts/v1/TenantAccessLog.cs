namespace Shuttle.Access.WebApi.Contracts.v1;

public class TenantAccessLog
{
    public Guid Id { get; set; }
    public DateTimeOffset AccessedAt { get; set; }
    public Guid TenantId { get; set; }
    public string TenantName { get; set; } = string.Empty;
    public string Application { get; set; } = string.Empty;
    public Guid? TenantAccessGrantId { get; set; }
    public string? TicketReference { get; set; }
    public Guid IdentityId { get; set; }
    public string IdentityName { get; set; } = string.Empty;
    public string Operation { get; set; } = string.Empty;
    public string? Scope { get; set; }
    public bool IsWrite { get; set; }
    public int Outcome { get; set; }
    public string OutcomeName { get; set; } = string.Empty;
    public List<string> FilterNames { get; set; } = [];
    public List<Guid> RecordIds { get; set; } = [];
    public int? RecordCount { get; set; }

    /// <summary>
    ///     The most recent entries come first.
    /// </summary>
    public class Specification
    {
        public Guid? TenantId { get; set; }
        public string Application { get; set; } = string.Empty;
        public Guid? TenantAccessGrantId { get; set; }
        public Guid? IdentityId { get; set; }

        /// <summary>
        ///     1 = Allowed; 2 = Denied; 3 = Allowed without the required grant.
        /// </summary>
        public int? Outcome { get; set; }

        public DateTimeOffset? AccessedAtFromInclusive { get; set; }
        public DateTimeOffset? AccessedAtToExclusive { get; set; }

        /// <summary>
        ///     Includes the emergency access that the tenant may not be told about.  It may not be set for anything that is
        ///     shown to the tenant.
        /// </summary>
        public bool ShouldIncludeInternal { get; set; }

        public int PageNumber { get; set; } = 1;

        /// <summary>
        ///     No more than 1000.
        /// </summary>
        public int PageSize { get; set; } = 100;
    }
}
