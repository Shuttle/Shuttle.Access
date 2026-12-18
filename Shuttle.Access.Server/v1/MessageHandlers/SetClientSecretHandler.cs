using Shuttle.Access.Messages.v1;
using Shuttle.Hopper;
using Shuttle.Mediator;

namespace Shuttle.Access.Server.v1.MessageHandlers;

public class SetClientSecretHandler(IMediator mediator) : IMessageHandler<SetClientSecret>
{
    public async Task HandleAsync(SetClientSecret message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        await mediator.SendAsync(new Application.SetClientSecret(message.Id, message.SecretHash, message.ExpiresAt, message.AuditTenantId, message.AuditIdentityName), cancellationToken);
    }
}
