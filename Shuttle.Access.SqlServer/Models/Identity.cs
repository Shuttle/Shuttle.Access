using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Shuttle.Access.SqlServer.Models;

[Table(nameof(Identity), Schema = "access")]
[Index(nameof(Name), IsUnique = true, Name = $"UX_{nameof(Identity)}_{nameof(Name)}")]
public class Identity
{
    /// <summary>
    ///     When the identity's current authenticator app was registered; null without one.
    /// </summary>
    public DateTimeOffset? AuthenticatorRegisteredAt { get; set; }

    public DateTimeOffset? DateActivated { get; set; }

    [Required]
    public DateTimeOffset DateRegistered { get; set; }

    [StringLength(500)]
    public string Description { get; set; } = string.Empty;

    [Key]
    public Guid Id { get; set; }

    public ICollection<IdentityAlternateName> IdentityAlternateNames { get; set; } = [];
    public ICollection<IdentityExternalLogin> IdentityExternalLogins { get; set; } = [];
    public ICollection<IdentityRole> IdentityRoles { get; set; } = [];
    public ICollection<IdentityTenant> IdentityTenants { get; set; } = [];

    [Required]
    [StringLength(320)]
    public string Name { get; set; } = string.Empty;

    [Required]
    [StringLength(320)]
    public string RegisteredBy { get; set; } = string.Empty;

    /// <summary>
    ///     The `IdentitySignInMethods` flags: 1 = Password, 2 = OAuth, 4 = OpenId.
    /// </summary>
    [Required]
    public int SignInMethods { get; set; } = (int)Access.Identity.DefaultSignInMethods;
}