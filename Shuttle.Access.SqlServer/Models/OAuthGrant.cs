using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Shuttle.Access.SqlServer.Models;

[Table(nameof(OAuthGrant), Schema = "access")]
[Index(nameof(ExpiryDate), Name = $"IX_{nameof(OAuthGrant)}_{nameof(ExpiryDate)}")]
public class OAuthGrant
{
    [StringLength(200)]
    public string CodeChallenge { get; set; } = string.Empty;

    [StringLength(200)]
    public string CodeVerifier { get; set; } = string.Empty;

    [Required]
    public string Data { get; set; } = "{}";

    [Required]
    public DateTimeOffset DateRegistered { get; set; }

    [Required]
    public DateTimeOffset ExpiryDate { get; set; }

    [Key]
    public Guid Id { get; set; }

    [Required]
    [StringLength(200)]
    public string ProviderName { get; set; } = string.Empty;
}
