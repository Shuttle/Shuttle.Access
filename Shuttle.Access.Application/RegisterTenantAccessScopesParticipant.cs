using Shuttle.Contract;
using Shuttle.Mediator;
using Shuttle.Recall;
using Shuttle.Recall.SqlServer.Storage;

namespace Shuttle.Access.Application;

/// <summary>
///     Written to the event stream directly, whatever the consistency mode, so that an application is told when its scopes
///     are refused.
/// </summary>
public class RegisterTenantAccessScopesParticipant(IEventStore eventStore, IIdKeyRepository idKeyRepository) : IParticipant<RegisterTenantAccessScopes>
{
    public async Task HandleAsync(RegisterTenantAccessScopes message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        if (message.Scopes.Count == 0)
        {
            throw new ArgumentException("At least one scope is required.");
        }

        var name = TenantAccessApplication.GetName(message.Scopes.First().Name);
        var key = TenantAccessApplication.Key(name);
        var id = await idKeyRepository.FindAsync(key, cancellationToken);
        var stream = await eventStore.GetAsync(id ?? Guid.NewGuid(), cancellationToken: cancellationToken);
        var application = new TenantAccessApplication();

        stream.Apply(application);

        if (id == null)
        {
            stream.Add(application.Register(name, message.ApplicationIdentityId));
        }
        else if (application.IdentityId != message.ApplicationIdentityId)
        {
            throw new TenantAccessRefusedException($"The scopes of application '{name}' have been registered by another identity.");
        }

        foreach (var scope in message.Scopes)
        {
            if (application.RegisterScope(scope) is { } scopeRegistered)
            {
                stream.Add(scopeRegistered);
            }
        }

        if (!stream.ShouldSave())
        {
            return;
        }

        // every rule is applied before the key is claimed, so that an invalid registration leaves nothing behind
        if (id == null)
        {
            await idKeyRepository.AddAsync(stream.Id, key, cancellationToken);
        }

        await eventStore.SaveAsync(stream, builder => builder.Audit(message), cancellationToken);
    }
}
