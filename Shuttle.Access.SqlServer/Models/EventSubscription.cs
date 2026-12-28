using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Shuttle.Access.SqlServer.Models;

/// <summary>
///     The subscriptions that have been registered with the web API.  Those of Shuttle.Access itself are in the
///     `SubscriberMessageType` table of Shuttle.Hopper.  There is deliberately no foreign key to the identity, since that table
///     is a projection which may be rebuilt.
/// </summary>
[Table(nameof(EventSubscription), Schema = "access")]
[Index(nameof(MessageType), nameof(InboxWorkTransportUri), IsUnique = true, Name = $"UX_{nameof(EventSubscription)}_{nameof(MessageType)}_{nameof(InboxWorkTransportUri)}")]
public class EventSubscription
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public Guid Id { get; set; }

    public Guid IdentityId { get; set; }

    [Required]
    [StringLength(250)]
    public string MessageType { get; set; } = string.Empty;

    [Required]
    [StringLength(250)]
    public string InboxWorkTransportUri { get; set; } = string.Empty;

    public DateTimeOffset RegisteredAt { get; set; }
}
