using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shuttle.Access.Server.v1.MessageHandlers;
using Shuttle.Contract;
using Shuttle.Hopper;
using Shuttle.Middleware;

namespace Shuttle.Access.Server;

public interface IKeepAliveMiddleware : IMiddleware<object>;

public class KeepAliveMiddleware(ILogger<KeepAliveMiddleware> logger, IBus bus, IKeepAliveContext keepAliveContext, IOptions<ServerOptions> serverOptions)
    : IKeepAliveMiddleware
{
    private readonly IBus _bus = Guard.AgainstNull(bus);
    private readonly IKeepAliveContext _keepAliveContext = Guard.AgainstNull(keepAliveContext);
    private readonly ILogger<KeepAliveMiddleware> _logger = Guard.AgainstNull(logger);
    private readonly ServerOptions _serverOptions = Guard.AgainstNull(Guard.AgainstNull(serverOptions).Value);

    public async Task InvokeAsync(IMiddlewareContext<object> context, MiddlewareDelegate next, CancellationToken cancellationToken = default)
    {
        if (_serverOptions.MonitorKeepAliveInterval.Equals(TimeSpan.Zero) || await _keepAliveContext.GetShouldIgnoreAsync())
        {
            await Guard.AgainstNull(next)(cancellationToken);

            return;
        }

        var ignoreTillDate = _keepAliveContext.GetIgnoreTillDate();

        await _bus.SendAsync(new MonitorKeepAlive(), builder =>
        {
            builder.ToSelf().DeferUntil(ignoreTillDate);
        }, cancellationToken);

        await _keepAliveContext.SentAsync();

        _logger.LogDebug("[keep-alive] : ignore till date = '{IgnoreTillDate:O}'", ignoreTillDate);

        await next(cancellationToken);
    }
}
