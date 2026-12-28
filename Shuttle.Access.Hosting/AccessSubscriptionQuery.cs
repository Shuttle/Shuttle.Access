using System.Transactions;
using Microsoft.Extensions.DependencyInjection;
using Shuttle.Contract;
using Shuttle.Hopper;

namespace Shuttle.Access.Hosting;

/// <summary>
///     Adds the subscriptions that have been registered with the web API to those of Shuttle.Access itself.
/// </summary>
public class AccessSubscriptionQuery(ISubscriptionQuery subscriptionQuery, IServiceScopeFactory serviceScopeFactory) : ISubscriptionQuery
{
    public async Task<IEnumerable<string>> GetSubscribedUrisAsync(string messageType, CancellationToken cancellationToken = default)
    {
        Guard.AgainstEmpty(messageType);

        var uris = await subscriptionQuery.GetSubscribedUrisAsync(messageType, cancellationToken);

        // as for the query of Shuttle.Hopper, this may not become part of the transaction in which the message is published
        using var transactionScope = new TransactionScope(TransactionScopeOption.Suppress, TransactionScopeAsyncFlowOption.Enabled);
        await using var serviceScope = serviceScopeFactory.CreateAsyncScope();

        var subscriptions = await serviceScope.ServiceProvider.GetRequiredService<IEventSubscriptionQuery>()
            .SearchAsync(new Query.EventSubscription.Specification().WithMessageType(messageType).ExcludeRemovedIdentities(), cancellationToken);

        return uris.Concat(subscriptions.Select(item => item.InboxWorkTransportUri)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}
