using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shuttle.Contract;
using Shuttle.Hopper;
using Shuttle.Hopper.AzureStorageQueues;
using Shuttle.Hopper.RabbitMQ;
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

        /// <summary>
        ///     Registers each transport whose configuration section is present. The transport used for a given queue is
        ///     selected by the scheme of its URI (`azuresq://`, `rabbitmq://`), and the URI host selects the named options
        ///     instance (the child key of the transport section).
        /// </summary>
        public HopperBuilder UseConfiguredTransports(IConfiguration configuration)
        {
            Guard.AgainstNull(configuration);

            var registered = false;

            hopperBuilder
                .TryUseAzureStorageQueues(configuration, ref registered)
                .TryUseRabbitMQ(configuration, ref registered);

            if (!registered)
            {
                throw new ApplicationException($"No transport has been configured.  At least one of the following configuration sections is required, with a child section per transport name (e.g. `{AzureStorageQueueOptions.SectionName}:azure`): `{AzureStorageQueueOptions.SectionName}`, `{RabbitMQOptions.SectionName}`.");
            }

            return hopperBuilder;
        }

        private HopperBuilder TryUseAzureStorageQueues(IConfiguration configuration, ref bool registered)
        {
            var transports = configuration.GetSection(AzureStorageQueueOptions.SectionName).GetChildren().ToList();

            if (transports.Count == 0)
            {
                return hopperBuilder;
            }

            registered = true;

            return hopperBuilder.UseAzureStorageQueues(builder =>
            {
                foreach (var transport in transports)
                {
                    hopperBuilder.Services.AddSingleton(new ConfiguredTransport("azuresq", transport.Key));

                    builder.Configure(transport.Key, options =>
                    {
                        transport.Bind(options);

                        if (string.IsNullOrWhiteSpace(options.StorageAccount) && string.IsNullOrWhiteSpace(options.ConnectionString))
                        {
                            options.ConnectionString = configuration.GetConnectionString(transport.Key) ?? throw new ApplicationException($"Azure Storage Queues transport '{transport.Key}' requires either a `StorageAccount`, a `ConnectionString`, or a connection string named '{transport.Key}'.");
                        }
                    });
                }
            });
        }

        private HopperBuilder TryUseRabbitMQ(IConfiguration configuration, ref bool registered)
        {
            var transports = configuration.GetSection(RabbitMQOptions.SectionName).GetChildren().ToList();

            if (transports.Count == 0)
            {
                return hopperBuilder;
            }

            registered = true;

            return hopperBuilder.UseRabbitMQ(builder =>
            {
                foreach (var transport in transports)
                {
                    hopperBuilder.Services.AddSingleton(new ConfiguredTransport("rabbitmq", transport.Key));

                    builder.Configure(transport.Key, options => transport.Bind(options));
                }
            });
        }
    }
}
