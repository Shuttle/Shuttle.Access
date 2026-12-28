namespace Shuttle.Access.Events.TenantAccessGrant.v1;

public class Revoked
{
    public DateTimeOffset RevokedAt { get; set; }
    public Guid RevokedByIdentityId { get; set; }
    public string RevokedBy { get; set; } = string.Empty;

    /// <summary>
    ///     Emergency access that ends earlier also has to be reviewed earlier.
    /// </summary>
    public DateTimeOffset? ReviewDueAt { get; set; }
}
