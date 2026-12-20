using Shuttle.Access.Messages.v1;
using Shuttle.Hopper;
using Shuttle.Mediator;

namespace Shuttle.Access.Server.v1.MessageHandlers;

public class SetIdentitySignInMethodsHandler(IMediator mediator) : IMessageHandler<SetIdentitySignInMethods>
{
    public async Task HandleAsync(SetIdentitySignInMethods message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        await mediator.SendAsync(new Application.SetIdentitySignInMethods(message.Id, (IdentitySignInMethods)message.SignInMethods, message.AuditTenantId, message.AuditIdentityName), cancellationToken);
    }
}
