using Shuttle.Contract;
using Shuttle.Mediator;
using Shuttle.Recall;

namespace Shuttle.Access.Application;

public class RemoveClientRedirectUriParticipant(IEventStore eventStore) : IParticipant<RemoveClientRedirectUri>
{
    public async Task HandleAsync(RemoveClientRedirectUri message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        var stream = await eventStore.GetAsync(message.Id, cancellationToken);

        if (stream.IsEmpty)
        {
            return;
        }

        var client = stream.Get<Client>();

        switch (message.Type)
        {
            case ClientRedirectUriType.SignIn:
            {
                if (!client.ContainsRedirectUri(message.Uri))
                {
                    return;
                }

                stream.Add(client.RemoveRedirectUri(message.Uri));
                break;
            }
            case ClientRedirectUriType.PostLogout:
            {
                if (!client.ContainsPostLogoutRedirectUri(message.Uri))
                {
                    return;
                }

                stream.Add(client.RemovePostLogoutRedirectUri(message.Uri));
                break;
            }
        }

        await eventStore.SaveAsync(stream, builder => builder.Audit(message), cancellationToken);
    }
}
