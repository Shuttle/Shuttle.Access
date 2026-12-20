namespace Shuttle.Access.Messages.v1;

public class ClientStatusSet
{
    public string ClientId { get; set; } = string.Empty;
    public Guid Id { get; set; }
    public int Status { get; set; }
}
