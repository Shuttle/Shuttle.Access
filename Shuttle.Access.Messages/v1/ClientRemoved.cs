namespace Shuttle.Access.Messages.v1;

public class ClientRemoved
{
    public string ClientId { get; set; } = string.Empty;
    public Guid Id { get; set; }
}
