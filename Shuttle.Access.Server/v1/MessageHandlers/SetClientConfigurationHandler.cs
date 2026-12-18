using Shuttle.Access.Messages.v1;
using Shuttle.Hopper;
using Shuttle.Mediator;

namespace Shuttle.Access.Server.v1.MessageHandlers;

public class SetClientConfigurationHandler(IMediator mediator) : IMessageHandler<SetClientConfiguration>
{
    public async Task HandleAsync(SetClientConfiguration message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        await mediator.SendAsync(new Application.SetClientConfiguration(message.Id, message.Configuration.ToClientConfiguration(), message.AuditTenantId, message.AuditIdentityName), cancellationToken);
    }
}
