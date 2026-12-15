using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shuttle.Access.Messages.v1;
using Shuttle.Contract;
using Shuttle.Hopper;

namespace Shuttle.Access.Server;

public class ServerHostedService(IServiceScopeFactory serviceScopeFactory) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = Guard.AgainstNull(serviceScopeFactory).CreateScope();

        await scope.ServiceProvider.GetRequiredService<IBus>().SendAsync(new ConfigureApplication(), builder => builder.ToSelf(), cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
