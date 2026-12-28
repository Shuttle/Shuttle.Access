namespace Shuttle.Access.WebApi.Contracts.v1;

public class Subscription
{
    public Guid Id { get; set; }
    public Guid IdentityId { get; set; }

    /// <summary>
    ///     Empty when the identity has been removed, in which case nothing is sent anymore.
    /// </summary>
    public string IdentityName { get; set; } = string.Empty;

    public string MessageType { get; set; } = string.Empty;
    public string InboxWorkTransportUri { get; set; } = string.Empty;
    public DateTimeOffset RegisteredAt { get; set; }

    public class Specification
    {
        public Guid? IdentityId { get; set; }
        public string MessageType { get; set; } = string.Empty;
    }
}
