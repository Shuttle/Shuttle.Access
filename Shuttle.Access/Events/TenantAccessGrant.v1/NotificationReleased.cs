namespace Shuttle.Access.Events.TenantAccessGrant.v1;

/// <summary>
///     The tenant may be told about the emergency access from now on.
/// </summary>
public class NotificationReleased
{
    public DateTimeOffset ReleasedAt { get; set; }
    public Guid ReleasedByIdentityId { get; set; }
    public string ReleasedBy { get; set; } = string.Empty;
}
