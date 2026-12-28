using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Shuttle.Access.SqlServer.Models;

/// <summary>
///     There is no foreign key to the tenant, since the grants have to remain when a tenant is removed.
/// </summary>
[Table(nameof(TenantAccessGrant), Schema = "access")]
[Index(nameof(TenantId), nameof(ExpiresAt), Name = $"IX_{nameof(TenantAccessGrant)}_{nameof(TenantId)}_{nameof(ExpiresAt)}")]
public class TenantAccessGrant
{
    [Key]
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }
    public int Type { get; set; }

    [Required]
    [StringLength(TenantAccessApplication.MaximumScopeNameLength)]
    public string Application { get; set; } = string.Empty;

    [Required]
    [StringLength(Access.TenantAccessGrant.MaximumTicketReferenceLength)]
    public string TicketReference { get; set; } = string.Empty;

    [Required]
    [StringLength(Access.TenantAccessGrant.MaximumReasonLength)]
    public string Reason { get; set; } = string.Empty;

    public List<string> Scopes { get; set; } = [];
    public bool IsWriteAllowed { get; set; }
    public int DurationHours { get; set; }
    public DateTimeOffset? RequestedAt { get; set; }

    [StringLength(Access.TenantAccessGrant.MaximumNameLength)]
    public string? RequestedBy { get; set; }

    public DateTimeOffset? LapsesAt { get; set; }
    public DateTimeOffset? GrantedAt { get; set; }

    [StringLength(Access.TenantAccessGrant.MaximumNameLength)]
    public string? GrantedBy { get; set; }

    public DateTimeOffset? ExpiresAt { get; set; }
    public DateTimeOffset? DeclinedAt { get; set; }

    [StringLength(Access.TenantAccessGrant.MaximumNameLength)]
    public string? DeclinedBy { get; set; }

    public DateTimeOffset? RevokedAt { get; set; }

    [StringLength(Access.TenantAccessGrant.MaximumNameLength)]
    public string? RevokedBy { get; set; }

    // the remainder is only for emergency access
    public int? Category { get; set; }
    public bool IsUnapproved { get; set; }

    // the tenant may not be told about the access while this is set, and the notification has not been released
    [StringLength(Access.TenantAccessGrant.MaximumLegalBasisLength)]
    public string? LegalBasis { get; set; }

    [StringLength(Access.TenantAccessGrant.MaximumNameLength)]
    public string? LegalBasisConfirmedBy { get; set; }

    public DateTimeOffset? NotificationReleasedAt { get; set; }

    [StringLength(Access.TenantAccessGrant.MaximumNameLength)]
    public string? NotificationReleasedBy { get; set; }

    public DateTimeOffset? ReviewDueAt { get; set; }
    public DateTimeOffset? ReviewAlertedAt { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }

    [StringLength(Access.TenantAccessGrant.MaximumNameLength)]
    public string? ReviewedBy { get; set; }

    public int? ReviewOutcome { get; set; }

    [StringLength(Access.TenantAccessGrant.MaximumReviewNotesLength)]
    public string? ReviewNotes { get; set; }
}
