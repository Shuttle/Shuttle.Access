using Shuttle.Access.Messages.v1;
using Shuttle.Hopper;
using Shuttle.Mediator;

namespace Shuttle.Access.Server.v1.MessageHandlers;

public class RemoveClientRedirectUriHandler(IMediator mediator) : IMessageHandler<RemoveClientRedirectUri>
{
    public async Task HandleAsync(RemoveClientRedirectUri message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        await mediator.SendAsync(new Application.RemoveClientRedirectUri(message.Id, (ClientRedirectUriType)message.Type, message.Uri, message.AuditTenantId, message.AuditIdentityName), cancellationToken);
    }
}
