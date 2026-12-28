using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Shuttle.Access.SqlServer.Models;

/// <summary>
///     There are deliberately no foreign keys: the log outlives what it refers to.
/// </summary>
[Table(nameof(TenantAccessLog), Schema = "access")]
[Index(nameof(AccessedAt), Name = $"IX_{nameof(TenantAccessLog)}_{nameof(AccessedAt)}")]
[Index(nameof(TenantId), nameof(AccessedAt), Name = $"IX_{nameof(TenantAccessLog)}_{nameof(TenantId)}_{nameof(AccessedAt)}")]
[Index(nameof(TenantAccessGrantId), nameof(AccessedAt), Name = $"IX_{nameof(TenantAccessLog)}_{nameof(TenantAccessGrantId)}_{nameof(AccessedAt)}")]
public class TenantAccessLog
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public Guid Id { get; set; }

    public DateTimeOffset AccessedAt { get; set; }
    public Guid TenantId { get; set; }

    [Required]
    [StringLength(TenantAccessApplication.MaximumScopeNameLength)]
    public string Application { get; set; } = string.Empty;

    // not set when no grant is required, or when there is none
    public Guid? TenantAccessGrantId { get; set; }

    [StringLength(Access.TenantAccessGrant.MaximumTicketReferenceLength)]
    public string? TicketReference { get; set; }

    public Guid IdentityId { get; set; }

    [Required]
    [StringLength(Access.TenantAccessGrant.MaximumNameLength)]
    public string IdentityName { get; set; } = string.Empty;

    [Required]
    [StringLength(TenantAccessLogEntry.MaximumOperationLength)]
    public string Operation { get; set; } = string.Empty;

    [StringLength(TenantAccessApplication.MaximumScopeNameLength)]
    public string? Scope { get; set; }

    public bool IsWrite { get; set; }
    public int Outcome { get; set; }

    // the names of the filters that were used, never their values
    public List<string> FilterNames { get; set; } = [];

    // The identifiers that were returned or changed.  The count is only set once, also when two requests do so at the same time.
    public List<Guid> RecordIds { get; set; } = [];

    [ConcurrencyCheck]
    public int? RecordCount { get; set; }
}
