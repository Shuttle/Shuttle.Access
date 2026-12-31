using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shuttle.Contract;
using Shuttle.Hopper;
using Shuttle.Hopper.SqlServer.Subscription;

namespace Shuttle.Access.Hosting;

public static class HopperBuilderExtensions
{
    extension(HopperBuilder hopperBuilder)
    {
        /// <summary>
        ///     Publishes to the subscriptions of Shuttle.Access itself, as well as to those that other applications have
        ///     registered with the web API.  Everything that publishes has to use this.
        /// </summary>
        public HopperBuilder UseAccessSubscription(string connectionString)
        {
            Guard.AgainstNull(hopperBuilder);

            hopperBuilder.UseSqlServerSubscription(options =>
            {
                options.ConnectionString = connectionString;
                options.Schema = "access";
            });

            hopperBuilder.Services.TryAddSingleton<SubscriptionQuery>();
            hopperBuilder.Services.RemoveAll<ISubscriptionQuery>();
            hopperBuilder.Services.AddSingleton<ISubscriptionQuery>(serviceProvider =>
                new AccessSubscriptionQuery(serviceProvider.GetRequiredService<SubscriptionQuery>(), serviceProvider.GetRequiredService<IServiceScopeFactory>()));

            return hopperBuilder;
        }
    }
}
