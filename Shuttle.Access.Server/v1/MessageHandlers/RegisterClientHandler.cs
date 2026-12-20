using Shuttle.Access.Messages.v1;
using Shuttle.Hopper;
using Shuttle.Mediator;

namespace Shuttle.Access.Server.v1.MessageHandlers;

public class RegisterClientHandler(IMediator mediator) : IMessageHandler<RegisterClient>
{
    public async Task HandleAsync(RegisterClient message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        await mediator.SendAsync(new Application.RegisterClient(message.Id, message.ClientId, (ClientType)message.ClientType, (ClientApplicationType)message.ApplicationType, (ClientConsentType)message.ConsentType, message.Configuration.ToClientConfiguration(), message.AuditTenantId, message.AuditIdentityName)
        {
            SecretHash = message.SecretHash,
            SecretExpiresAt = message.SecretExpiresAt
        }, cancellationToken);
    }
}
