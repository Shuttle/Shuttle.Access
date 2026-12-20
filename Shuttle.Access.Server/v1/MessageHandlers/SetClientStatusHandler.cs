using Shuttle.Access.Messages.v1;
using Shuttle.Hopper;
using Shuttle.Mediator;

namespace Shuttle.Access.Server.v1.MessageHandlers;

public class SetClientStatusHandler(IMediator mediator) : IMessageHandler<SetClientStatus>
{
    public async Task HandleAsync(SetClientStatus message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        await mediator.SendAsync(new Application.SetClientStatus(message.Id, (ClientStatus)message.Status, message.AuditTenantId, message.AuditIdentityName), cancellationToken);
    }
}
