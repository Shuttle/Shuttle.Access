using Microsoft.Extensions.Options;
using Shuttle.Contract;
using Shuttle.Mediator;
using Shuttle.Recall;
using Shuttle.Recall.SqlServer.Storage;

namespace Shuttle.Access.Application;

public class RegisterClientParticipant(IOptions<AccessOptions> accessOptions, IEventStore eventStore, IIdKeyRepository idKeyRepository) : IParticipant<RegisterClient>
{
    public async Task HandleAsync(RegisterClient message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        var key = Client.Key(message.ClientId);

        if (await idKeyRepository.ContainsAsync(key, cancellationToken))
        {
            return;
        }

        var stream = (await eventStore.GetAsync(message.Id, cancellationToken)).MustBeEmpty();
        var client = stream.Get<Client>();

        // every rule is applied before the key is claimed, so that an invalid registration leaves nothing behind
        stream.Add(client.Register(message.ClientId, message.Configuration.DisplayName, message.ClientType, message.ApplicationType, message.ConsentType));

        foreach (var @event in client.Configure(message.Configuration))
        {
            stream.Add(@event);
        }

        var allowHttp = accessOptions.Value.ClientRegistration.AllowHttpRedirectUris;

        foreach (var uri in message.RedirectUris.Where(uri => !client.ContainsRedirectUri(uri)))
        {
            stream.Add(client.AddRedirectUri(uri, allowHttp));
        }

        foreach (var uri in message.PostLogoutRedirectUris.Where(uri => !client.ContainsPostLogoutRedirectUri(uri)))
        {
            stream.Add(client.AddPostLogoutRedirectUri(uri, allowHttp));
        }

        if (message.SecretHash.Length > 0)
        {
            stream.Add(client.SetSecret(message.SecretHash, DateTimeOffset.UtcNow, message.SecretExpiresAt));
        }

        await idKeyRepository.AddAsync(message.Id, key, cancellationToken);

        await eventStore.SaveAsync(stream, builder => builder.Audit(message), cancellationToken);
    }
}
