using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Shuttle.Access.SqlServer.Models;

[Table(nameof(Client), Schema = "access")]
[Index(nameof(ClientId), IsUnique = true, Name = $"UX_{nameof(Client)}_{nameof(ClientId)}")]
public class Client
{
    [Required]
    public int ApplicationType { get; set; }

    [Required]
    [StringLength(100)]
    public string ClientId { get; set; } = string.Empty;

    [Required]
    public int ClientType { get; set; }

    [Required]
    public int ConsentType { get; set; }

    public DateTimeOffset? SecretSetAt { get; set; }

    [Required]
    [StringLength(200)]
    public string DisplayName { get; set; } = string.Empty;

    public List<string> GrantTypes { get; set; } = [];

    [Key]
    public Guid Id { get; set; }

    public Guid? IdentityId { get; set; }

    public string? JsonWebKeySet { get; set; }

    public List<string> PostLogoutRedirectUris { get; set; } = [];

    public List<string> RedirectUris { get; set; } = [];

    public List<string> Scopes { get; set; } = [];

    public DateTimeOffset? SecretExpiresAt { get; set; }

    [MaxLength(128)]
    public byte[]? SecretHash { get; set; }

    [Required]
    public int Status { get; set; }
}
