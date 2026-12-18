using Microsoft.Extensions.Options;
using Shuttle.Contract;
using Shuttle.Mediator;
using Shuttle.Recall;

namespace Shuttle.Access.Application;

public class AddClientRedirectUriParticipant(IOptions<AccessOptions> accessOptions, IEventStore eventStore) : IParticipant<AddClientRedirectUri>
{
    public async Task HandleAsync(AddClientRedirectUri message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        var stream = await eventStore.GetAsync(message.Id, cancellationToken);

        if (stream.IsEmpty)
        {
            return;
        }

        var client = stream.Get<Client>();
        var allowHttp = accessOptions.Value.ClientRegistration.AllowHttpRedirectUris;

        switch (message.Type)
        {
            case ClientRedirectUriType.SignIn:
            {
                if (client.ContainsRedirectUri(message.Uri))
                {
                    return;
                }

                stream.Add(client.AddRedirectUri(message.Uri, allowHttp));
                break;
            }
            case ClientRedirectUriType.PostLogout:
            {
                if (client.ContainsPostLogoutRedirectUri(message.Uri))
                {
                    return;
                }

                stream.Add(client.AddPostLogoutRedirectUri(message.Uri, allowHttp));
                break;
            }
        }

        await eventStore.SaveAsync(stream, builder => builder.Audit(message), cancellationToken);
    }
}
