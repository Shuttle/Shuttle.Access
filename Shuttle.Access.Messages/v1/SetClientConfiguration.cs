namespace Shuttle.Access.Messages.v1;

public class SetClientConfiguration : AuditMessage
{
    public ClientConfiguration Configuration { get; set; } = new();
    public Guid Id { get; set; }
}
