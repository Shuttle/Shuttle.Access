namespace Shuttle.Access.Messages.v1;

public class SetClientStatus : AuditMessage
{
    public Guid Id { get; set; }
    public int Status { get; set; }
}
