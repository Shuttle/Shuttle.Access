using Shuttle.Mediator;
using Shuttle.Recall;
using Shuttle.Recall.SqlServer.Storage;

namespace Shuttle.Access.Application;

public class RegisterIdentityParticipant(IEventStore eventStore, IIdKeyRepository idKeyRepository, ITenantQuery tenantQuery) : IParticipant<RegisterIdentity>
{
    public async Task HandleAsync(RegisterIdentity message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(eventStore);
        ArgumentNullException.ThrowIfNull(idKeyRepository);
        ArgumentNullException.ThrowIfNull(tenantQuery);

        var key = Identity.Key(message.Name);

        EventStream stream;
        Identity aggregate;

        var existingId = await idKeyRepository.FindAsync(key, cancellationToken);

        if (!existingId.HasValue)
        {
            await idKeyRepository.AddAsync(message.Id, key, cancellationToken);

            stream = (await eventStore.GetAsync(message.Id, cancellationToken)).MustBeEmpty();
            aggregate = stream.Get<Identity>();

            var registered = aggregate.Register(message.Name, message.Description, message.PasswordHash, message.RegisteredBy, message.Activated, message.SignInMethods);

            stream.Add(registered);

            // linked only to an identity registered here: an existing identity with the name is linked (if at all) only
            // by a sign-in through a provider that is trusted to link by name
            if (message.ExternalLogin is { } externalLogin && !await idKeyRepository.ContainsAsync(externalLogin.Key(), cancellationToken))
            {
                stream.Add(aggregate.LinkExternalLogin(externalLogin.Method, externalLogin.Provider, externalLogin.Subject, DateTimeOffset.UtcNow));

                await idKeyRepository.AddAsync(message.Id, externalLogin.Key(), cancellationToken);
            }
        }
        else
        {
            // the name already belongs to an identity, which is the one that is activated and given the tenants and roles,
            // rather than an empty stream for the (different) id of the message
            stream = await eventStore.GetAsync(existingId.Value, cancellationToken);
            aggregate = stream.Get<Identity>();
        }

        if (message.Activated && !aggregate.Activated)
        {
            stream.Add(aggregate.Activate(DateTimeOffset.UtcNow));
        }

        if (!message.HasTenantIds)
        {
            var specification = new Query.Tenant.Specification().IncludeActiveOnly();

            if (await tenantQuery.CountAsync(specification, cancellationToken) == 1)
            {
                message.AddTenantId((await tenantQuery.SearchAsync(specification, cancellationToken)).First().Id);
            }
        }

        foreach (var tenantId in message.TenantIds)
        {
            if (aggregate.IsInTenant(tenantId))
            {
                continue;
            }

            stream.Add(aggregate.AddTenant(tenantId));
        }

        foreach (var roleId in message.RoleIds)
        {
            if (aggregate.IsInRole(roleId))
            {
                continue;
            }

            stream.Add(aggregate.AddRole(roleId));
        }

        if (!stream.ShouldSave())
        {
            return;
        }

        await eventStore.SaveAsync(stream, cancellationToken);
    }
}