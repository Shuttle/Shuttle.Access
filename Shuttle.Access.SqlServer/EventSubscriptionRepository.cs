using Microsoft.EntityFrameworkCore;
using Shuttle.Contract;

namespace Shuttle.Access.SqlServer;

public class EventSubscriptionRepository(AccessDbContext accessDbContext) : IEventSubscriptionRepository
{
    public async Task RegisterAsync(Guid identityId, string inboxWorkTransportUri, IReadOnlyCollection<string> messageTypes, DateTimeOffset registeredAt, CancellationToken cancellationToken = default)
    {
        Guard.AgainstEmpty(identityId);
        Guard.AgainstEmpty(inboxWorkTransportUri);
        Guard.AgainstNull(messageTypes);

        try
        {
            await AddAsync(identityId, inboxWorkTransportUri, messageTypes, registeredAt, cancellationToken);
        }
        catch (DbUpdateException)
        {
            // instances of an application that start together register the same subscriptions
            accessDbContext.ChangeTracker.Clear();

            await AddAsync(identityId, inboxWorkTransportUri, messageTypes, registeredAt, cancellationToken);
        }
    }

    public async Task<bool> RemoveAsync(Guid id, Guid? identityId, CancellationToken cancellationToken = default)
    {
        var model = await accessDbContext.EventSubscriptions.FirstOrDefaultAsync(item => item.Id == id && (identityId == null || item.IdentityId == identityId), cancellationToken);

        if (model == null)
        {
            return false;
        }

        accessDbContext.EventSubscriptions.Remove(model);

        await accessDbContext.SaveChangesAsync(cancellationToken);

        return true;
    }

    private async Task AddAsync(Guid identityId, string inboxWorkTransportUri, IReadOnlyCollection<string> messageTypes, DateTimeOffset registeredAt, CancellationToken cancellationToken)
    {
        var models = await accessDbContext.EventSubscriptions.Where(item => item.InboxWorkTransportUri == inboxWorkTransportUri).ToListAsync(cancellationToken);
        var others = models.Where(item => item.IdentityId != identityId).ToList();

        if (others.Count > 0)
        {
            var otherIds = others.Select(item => item.IdentityId).Distinct().ToList();

            if (await accessDbContext.Identities.AnyAsync(item => otherIds.Contains(item.Id), cancellationToken))
            {
                throw new DomainException($"The inbox '{inboxWorkTransportUri}' has been registered by another identity.");
            }

            // saved separately, since the same message types may be added again
            accessDbContext.EventSubscriptions.RemoveRange(others);

            await accessDbContext.SaveChangesAsync(cancellationToken);
        }

        var registered = models.Except(others).Select(item => item.MessageType).ToHashSet();

        accessDbContext.EventSubscriptions.AddRange(messageTypes.Distinct().Where(messageType => !registered.Contains(messageType)).Select(messageType => new Models.EventSubscription
        {
            Id = Guid.NewGuid(),
            IdentityId = identityId,
            MessageType = messageType,
            InboxWorkTransportUri = inboxWorkTransportUri,
            RegisteredAt = registeredAt
        }));

        await accessDbContext.SaveChangesAsync(cancellationToken);
    }
}
