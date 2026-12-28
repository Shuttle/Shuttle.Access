namespace Shuttle.Access.Events.TenantAccessGrant.v1;

/// <summary>
///     The application has sent the alert that the review is overdue, which is recorded so that it is only sent once.
/// </summary>
public class ReviewAlerted
{
    public DateTimeOffset AlertedAt { get; set; }
}
