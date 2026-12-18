using Shuttle.Access.Messages.v1;
using Shuttle.Hopper;
using Shuttle.Mediator;

namespace Shuttle.Access.Server.v1.MessageHandlers;

public class AddClientRedirectUriHandler(IMediator mediator) : IMessageHandler<AddClientRedirectUri>
{
    public async Task HandleAsync(AddClientRedirectUri message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        await mediator.SendAsync(new Application.AddClientRedirectUri(message.Id, (ClientRedirectUriType)message.Type, message.Uri, message.AuditTenantId, message.AuditIdentityName), cancellationToken);
    }
}
