using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using Shuttle.Access.Application;
using Shuttle.Access.WebApi;
using Shuttle.Mediator;

namespace Shuttle.Access.Tests;

[TestFixture]
public class ConfigureApplicationHostedServiceFixture
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private static ServiceProvider GetServiceProvider(Attempts attempts, TimeProvider? timeProvider, RecordingLogger logger)
    {
        var services = new ServiceCollection();

        services
            .AddSingleton(attempts)
            .AddScoped<ScopeMarker>()
            .AddSingleton<ILogger<ConfigureApplicationHostedService>>(logger)
            .AddSingleton(Options.Create(new ApiOptions { ConfigureApplicationTimeout = TimeSpan.FromSeconds(7) }))
            .AddSingleton<ConfigureApplicationHostedService>()
            .AddMediator()
            .AddParticipant<FixtureParticipant>();

        if (timeProvider != null)
        {
            services.AddSingleton(timeProvider);
        }

        return services.BuildServiceProvider(true);
    }

    [Test]
    public async Task Should_configure_the_application_before_it_starts_when_the_projections_are_up_to_date_async()
    {
        var attempts = new Attempts(_ => { });
        var timeProvider = new RetryTimeProvider(true);

        await using var serviceProvider = GetServiceProvider(attempts, timeProvider, new());

        var service = serviceProvider.GetRequiredService<ConfigureApplicationHostedService>();

        await service.StartAsync(CancellationToken.None);

        Assert.That(attempts.Count, Is.EqualTo(1));
        Assert.That(attempts.Timeout, Is.EqualTo(TimeSpan.FromSeconds(7)));

        await service.StopAsync(CancellationToken.None);

        Assert.That(attempts.Count, Is.EqualTo(1));
        Assert.That(timeProvider.Delays, Is.Empty);
    }

    [Test]
    public async Task Should_retry_in_the_background_until_the_projections_are_up_to_date_async()
    {
        var attempts = new Attempts(attempt =>
        {
            if (attempt.Number < 4)
            {
                attempt.Message.Retry();
            }
        });
        var timeProvider = new RetryTimeProvider(true);
        var logger = new RecordingLogger();

        await using var serviceProvider = GetServiceProvider(attempts, timeProvider, logger);

        var service = serviceProvider.GetRequiredService<ConfigureApplicationHostedService>();

        await service.StartAsync(CancellationToken.None);
        await logger.Configured.WaitAsync(Timeout);
        await service.StopAsync(CancellationToken.None);

        Assert.That(attempts.Count, Is.EqualTo(4));
        Assert.That(attempts.ScopeCount, Is.EqualTo(4), "Each attempt needs its own scope, since a scoped `DbContext` may otherwise return what it has read before.");
        Assert.That(timeProvider.Delays, Is.EqualTo(Enumerable.Repeat(ConfigureApplicationHostedService.RetryInterval, 3)));
    }

    [Test]
    public async Task Should_not_wait_for_the_projections_to_start_or_stop_async()
    {
        var attempts = new Attempts(attempt => attempt.Message.Retry());

        await using var serviceProvider = GetServiceProvider(attempts, new RetryTimeProvider(false), new());

        var service = serviceProvider.GetRequiredService<ConfigureApplicationHostedService>();

        await service.StartAsync(CancellationToken.None).WaitAsync(Timeout);
        await service.StopAsync(CancellationToken.None).WaitAsync(Timeout);

        Assert.That(attempts.Count, Is.EqualTo(1));
    }

    [Test]
    public async Task Should_retry_when_an_attempt_in_the_background_fails_async()
    {
        var attempts = new Attempts(attempt =>
        {
            switch (attempt.Number)
            {
                case 1:
                {
                    attempt.Message.Retry();
                    break;
                }
                case 2:
                {
                    throw new ApplicationException("failure");
                }
            }
        });
        var logger = new RecordingLogger();

        await using var serviceProvider = GetServiceProvider(attempts, new RetryTimeProvider(true), logger);

        var service = serviceProvider.GetRequiredService<ConfigureApplicationHostedService>();

        await service.StartAsync(CancellationToken.None);
        await logger.Configured.WaitAsync(Timeout);
        await service.StopAsync(CancellationToken.None);

        Assert.That(attempts.Count, Is.EqualTo(3));
        Assert.That(logger.ErrorCount, Is.EqualTo(1));
    }

    [Test]
    public async Task Should_not_start_when_the_first_attempt_fails_async()
    {
        var attempts = new Attempts(_ => throw new ApplicationException("failure"));

        await using var serviceProvider = GetServiceProvider(attempts, new RetryTimeProvider(true), new());

        var service = serviceProvider.GetRequiredService<ConfigureApplicationHostedService>();

        Assert.That(async () => await service.StartAsync(CancellationToken.None), Throws.Exception);
        Assert.That(attempts.Count, Is.EqualTo(1));
    }

    [Test]
    public async Task Should_not_require_a_time_provider_async()
    {
        // it is only registered when the authorization server is enabled
        var attempts = new Attempts(_ => { });

        await using var serviceProvider = GetServiceProvider(attempts, null, new());

        await serviceProvider.GetRequiredService<ConfigureApplicationHostedService>().StartAsync(CancellationToken.None);

        Assert.That(attempts.Count, Is.EqualTo(1));
    }

    private record Attempt(int Number, ConfigureApplication Message);

    private class ScopeMarker;

    private class Attempts(Action<Attempt> handle)
    {
        private readonly HashSet<ScopeMarker> _scopes = [];

        public int Count { get; private set; }
        public int ScopeCount => _scopes.Count;
        public TimeSpan Timeout { get; private set; }

        public void Handle(ConfigureApplication message, ScopeMarker scopeMarker)
        {
            _scopes.Add(scopeMarker);
            Timeout = message.Timeout;
            handle(new(++Count, message));
        }
    }

    private class FixtureParticipant(Attempts attempts, ScopeMarker scopeMarker) : IParticipant<ConfigureApplication>
    {
        public Task HandleAsync(ConfigureApplication message, CancellationToken cancellationToken = default)
        {
            attempts.Handle(message, scopeMarker);

            return Task.CompletedTask;
        }
    }

    // records the delays, which either end at once or never
    private class RetryTimeProvider(bool isElapsing) : TimeProvider
    {
        public List<TimeSpan> Delays { get; } = [];

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            Delays.Add(dueTime);

            return base.CreateTimer(callback, state, isElapsing ? TimeSpan.FromMilliseconds(1) : TimeSpan.FromMilliseconds(-1), period);
        }
    }

    private class RecordingLogger : ILogger<ConfigureApplicationHostedService>
    {
        private readonly TaskCompletionSource _logged = new(TaskCreationOptions.RunContinuationsAsynchronously);

        // the last entry of a retry that has succeeded
        public Task Configured => _logged.Task;

        public int ErrorCount { get; private set; }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error)
            {
                ErrorCount++;
            }

            if (formatter(state, exception) == "The application has been configured.")
            {
                _logged.TrySetResult();
            }
        }
    }
}
