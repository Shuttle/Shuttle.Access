using Shuttle.Plugins;
﻿using System.Data.Common;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Serilog;
using Shuttle.Access.Application;
using Shuttle.Access.EventProcessing.v1.EventHandlers;
using Shuttle.Access.Hosting;
using Shuttle.Access.SqlServer;
using Shuttle.Hopper;
using Shuttle.Mediator;
using Shuttle.Middleware;
using Shuttle.Recall;
using Shuttle.Recall.SqlServer.EventProcessing;
using Shuttle.Recall.SqlServer.Storage;

namespace Shuttle.Access.Server;

internal class Program
{
    private static async Task Main()
    {
        DbProviderFactories.RegisterFactory("Microsoft.Data.SqlClient", SqlClientFactory.Instance);

        Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

        var configurationFolder = Environment.GetEnvironmentVariable("CONFIGURATION_FOLDER");

        if (string.IsNullOrEmpty(configurationFolder))
        {
            throw new ApplicationException("Environment variable `CONFIGURATION_FOLDER` has not been set.");
        }

        var appsettingsPath = Path.Combine(configurationFolder, "appsettings.json");

        if (!File.Exists(appsettingsPath))
        {
            throw new ApplicationException($"File '{appsettingsPath}' cannot be accessed/found.");
        }

        await Host.CreateDefaultBuilder()
            .UseSerilog()
            .ConfigureServices(services =>
            {
                var configuration = new ConfigurationBuilder()
                    .AddJsonFile(appsettingsPath)
                    .AddUserSecrets<Program>()
                    .AddEnvironmentVariables()
                    .Build();

                Log.Logger = new LoggerConfiguration()
                    .ReadFrom.Configuration(configuration)
                    .CreateLogger();

                var accessConnectionString = configuration.GetConnectionString("Access") ?? throw new ApplicationException("Missing connection string 'Access'.");

                services
                    .AddSingleton<IConfiguration>(configuration)
                    .AddSingleton<IKeepAliveContext, KeepAliveContext>()
                    .AddSingleton<IEventSubscriptionPolicy, EventSubscriptionPolicy>()
                    .AddOptions<ServerOptions>().Bind(configuration.GetSection(ServerOptions.SectionName))
                    .Services
                    .AddSingleton<IValidateOptions<AccessOptions>, AccessOptionsEnvironmentValidator>()
                    .AddSingleton<IValidateOptions<SqlServerStorageOptions>, IdKeySecretOptionsValidator>()
                    .AddAccess(options =>
                    {
                        // previously unbound: the server ignored `Shuttle:Access` (system tenant, administrator
                        // password, session settings) and always used the defaults
                        configuration.GetSection(AccessOptions.SectionName).Bind(options);
                    })
                    .UseSqlServer(options =>
                    {
                        options.ConnectionString = accessConnectionString;
                    })
                    .Services
                    .AddMiddleware(options =>
                    {
                        options.MiddlewareFailed += (eventArgs, _) =>
                        {
                            Log.Error(eventArgs.Exception, "[middleware failed] : type = '{MiddlewareType}'", eventArgs.MiddlewareType.FullName);
                            return Task.CompletedTask;
                        };
                    })
                    .AddMiddlewareFrom(typeof(Program).Assembly)
                    .ConfigureMiddleware<InboxMessageMiddleware>(definition => definition.InsertAfter<IReceiveWorkMessageMiddleware, IKeepAliveMiddleware>())
                    .Services
                    .AddPlugins(configuration, options =>
                    {
                        options.PluginFolder = Environment.GetEnvironmentVariable("PLUGINS_FOLDER") ?? options.PluginFolder;
                        options.SettingsFolder = configurationFolder;
                    })
                    .AddHopper(options => configuration.GetSection(HopperOptions.SectionName).Bind(options))
                    .UseAccessSubscription(accessConnectionString)
                    .AddMessageHandlersFrom(typeof(Program).Assembly)
                    .Services
                    .AddRecall(options =>
                    {
                        configuration.GetSection(RecallOptions.SectionName).Bind(options);
                    })
                    .UseSqlServerEventStorage(options =>
                    {
                        configuration.GetSection(SqlServerStorageOptions.SectionName).Bind(options);

                        options.ConnectionString = accessConnectionString;
                        options.Schema = "access";
                    })
                    .RegisterPrimitiveEventSequencing()
                    .UseSqlServerEventProcessing(options =>
                    {
                        configuration.GetSection(SqlServerEventProcessingOptions.SectionName).Bind(options);
                    })
                    .AddProjection<ClientHandler>(ProjectionNames.Client)
                    .AddProjection<IdentityHandler>(ProjectionNames.Identity)
                    .AddProjection<PermissionHandler>(ProjectionNames.Permission)
                    .AddProjection<RoleHandler>(ProjectionNames.Role)
                    .AddProjection<TenantHandler>(ProjectionNames.Tenant)
                    .AddProjection<TenantAccessHandler>(ProjectionNames.TenantAccess)
                    .Services
                    .AddMediator()
                    .AddParticipantsFrom(typeof(SessionRequest).Assembly)
                    .Services
                    .AddSingleton<IPasswordGenerator, DefaultPasswordGenerator>()
                    .AddSingleton<IHostedService, ServerHostedService>();
            })
            .Build()
            .RunAsync();
    }
}