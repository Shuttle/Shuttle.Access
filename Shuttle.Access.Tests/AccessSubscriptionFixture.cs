using System.Collections.Concurrent;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using NUnit.Framework;
using Shuttle.Access.Hosting;
using Shuttle.Access.Messages.v1;
using Shuttle.Hopper;
using Shuttle.Middleware;

namespace Shuttle.Access.Tests;

[TestFixture]
public class AccessSubscriptionFixture
{
    [Test]
    public void Should_use_the_registered_subscriptions_and_the_configured_transports()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
        [
            new("Shuttle:Hopper:RabbitMQ:.:Host", "localhost"),
            new("Shuttle:Hopper:AzureStorageQueues:azure:ConnectionString", "UseDevelopmentStorage=true")
        ]).Build();
        var services = new ServiceCollection();

        services.AddLogging();
        services.AddHopper().UseConfiguredTransports(configuration).UseAccessSubscription("Server=none");
        services.AddSingleton<IEventSubscriptionPolicy, EventSubscriptionPolicy>();

        using var serviceProvider = services.BuildServiceProvider();

        Assert.That(serviceProvider.GetServices<ISubscriptionQuery>().Single(), Is.TypeOf<AccessSubscriptionQuery>());

        var policy = serviceProvider.GetRequiredService<IEventSubscriptionPolicy>();

        Assert.That(policy.GetInboxWorkTransportUri("rabbitmq://./sample-work"), Is.EqualTo("rabbitmq://./sample-work"));
        Assert.That(policy.GetInboxWorkTransportUri("azuresq://azure/sample-work"), Is.EqualTo("azuresq://azure/sample-work"));
        Assert.Throws<ArgumentException>(() => policy.GetInboxWorkTransportUri("azuresq://other/sample-work"));
    }

    [Test]
    public async Task Should_deliver_to_the_other_inboxes_when_one_is_failing_and_there_is_an_outbox()
    {
        var transports = new FixtureTransportFactory();
        var subscriptionQuery = new Mock<ISubscriptionQuery>();

        subscriptionQuery.Setup(m => m.GetSubscribedUrisAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(["fixture://./failing", "fixture://./working"]);

        var services = new ServiceCollection();

        services.AddLogging();
        services.AddSingleton<ITransportFactory>(transports);
        services.AddSingleton(subscriptionQuery.Object);
        services.AddHopper(options =>
        {
            options.Outbox.WorkTransportUri = new("fixture://./outbox");
            options.Outbox.ErrorTransportUri = new("fixture://./error");
            options.Outbox.IdleDurations = [TimeSpan.FromMilliseconds(10)];
        });

        await using var serviceProvider = services.BuildServiceProvider();

        var busControl = serviceProvider.GetRequiredService<IBusControl>();

        await busControl.StartAsync();

        try
        {
            using var scope = serviceProvider.CreateScope();

            await scope.ServiceProvider.GetRequiredService<IBus>().PublishAsync(new TenantAccessRevoked { Id = Guid.NewGuid() });

            Assert.That(() => transports.GetCount("working"), Is.EqualTo(1).After(10000, 25));
            Assert.That(() => transports.GetCount("error"), Is.EqualTo(1).After(10000, 25));
        }
        finally
        {
            await busControl.StopAsync();
        }

        Assert.That(transports.GetCount("working"), Is.EqualTo(1));
        Assert.That(transports.GetCount("outbox"), Is.Zero);
    }

    private class FixtureTransportFactory : ITransportFactory
    {
        private readonly ConcurrentDictionary<string, FixtureTransport> _transports = new();

        public string Scheme => "fixture";

        public Task<ITransport> CreateAsync(Uri uri, CancellationToken cancellationToken = default)
        {
            var transportUri = new TransportUri(uri);

            return Task.FromResult<ITransport>(_transports.GetOrAdd(transportUri.TransportName, _ => new(transportUri)));
        }

        public int GetCount(string name)
        {
            return _transports.TryGetValue(name, out var transport) ? transport.Count : 0;
        }
    }

    private class FixtureTransport(TransportUri uri) : ITransport
    {
        private readonly ConcurrentQueue<byte[]> _messages = new();

        public int Count => _messages.Count;
        public TransportType Type => TransportType.Queue;
        public TransportUri Uri => uri;

        public Task AcknowledgeAsync(object acknowledgementToken, IMiddlewareContext context, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public ValueTask<bool> HasPendingAsync(CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult(!_messages.IsEmpty);
        }

        public Task<ReceivedMessage?> ReceiveAsync(IMiddlewareContext context, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_messages.TryDequeue(out var message) ? new ReceivedMessage(new MemoryStream(message), message) : null);
        }

        public Task ReleaseAsync(object acknowledgementToken, IMiddlewareContext context, CancellationToken cancellationToken = default)
        {
            _messages.Enqueue((byte[])acknowledgementToken);

            return Task.CompletedTask;
        }

        public async Task SendAsync(Stream stream, IMiddlewareContext context, CancellationToken cancellationToken = default)
        {
            if (Uri.TransportName == "failing")
            {
                throw new InvalidOperationException("The inbox is not available.");
            }

            // as the actual transports do, since a message that is retried has already been read
            stream.Position = 0;

            using var memoryStream = new MemoryStream();

            await stream.CopyToAsync(memoryStream, cancellationToken);

            _messages.Enqueue(memoryStream.ToArray());
        }
    }
}
