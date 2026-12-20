using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Shuttle.Access.SqlServer.Models;

[Table(nameof(IdentityExternalLogin), Schema = "access")]
[Index(nameof(Method), nameof(Provider), nameof(Subject), IsUnique = true, Name = $"UX_{nameof(IdentityExternalLogin)}_{nameof(Method)}_{nameof(Provider)}_{nameof(Subject)}")]
[Index(nameof(IdentityId), Name = $"IX_{nameof(IdentityExternalLogin)}_{nameof(IdentityId)}")]
public class IdentityExternalLogin
{
    [Key]
    public Guid Id { get; set; }

    public Identity Identity { get; set; } = null!;

    [Required]
    public Guid IdentityId { get; set; }

    [Required]
    public DateTimeOffset LinkedAt { get; set; }

    /// <summary>
    ///     The `IdentitySignInMethods` flag of the login: 2 = OAuth, 4 = OpenId.
    /// </summary>
    [Required]
    public int Method { get; set; }

    /// <summary>
    ///     The OAuth provider name, or the URI of the OpenID Connect issuer.
    /// </summary>
    [Required]
    [StringLength(400)]
    public string Provider { get; set; } = string.Empty;

    [Required]
    [StringLength(255)]
    public string Subject { get; set; } = string.Empty;
}
