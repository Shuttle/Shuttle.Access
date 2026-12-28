using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Shuttle.Access.SqlServer.Models;

[Table(nameof(TenantAccessScope), Schema = "access")]
[Index(nameof(IdentityId), nameof(Application), Name = $"IX_{nameof(TenantAccessScope)}_{nameof(IdentityId)}_{nameof(Application)}")]
public class TenantAccessScope
{
    [Key]
    [StringLength(TenantAccessApplication.MaximumScopeNameLength)]
    public string Name { get; set; } = string.Empty;

    [Required]
    [StringLength(TenantAccessApplication.MaximumScopeNameLength)]
    public string Application { get; set; } = string.Empty;

    [Required]
    [StringLength(TenantAccessApplication.MaximumScopeDescriptionLength)]
    public string Description { get; set; } = string.Empty;

    public bool IsWriteAvailable { get; set; }

    /// <summary>
    ///     The identity of the application.
    /// </summary>
    public Guid IdentityId { get; set; }
}
