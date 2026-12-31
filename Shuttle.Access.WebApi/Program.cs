using Shuttle.Plugins;
﻿using System.Data.Common;
using System.Net;
using System.Threading.RateLimiting;
using Asp.Versioning;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using Scalar.AspNetCore;
using Serilog;
using Shuttle.Access.Application;
using Shuttle.Access.AspNetCore;
using Shuttle.Access.EventProcessing.v1.EventHandlers;
using Shuttle.Access.Hosting;
using Shuttle.Access.Messages.v1;
using Shuttle.Access.SqlServer;
using Shuttle.Hopper;
using Shuttle.Mediator;
using Shuttle.Middleware;
using Shuttle.OAuth;
using Shuttle.Recall;
using Shuttle.Recall.SqlServer.EventProcessing;
using Shuttle.Recall.SqlServer.Storage;

namespace Shuttle.Access.WebApi;

public class Program
{
    public static async Task Main(string[] args)
    {
        DbProviderFactories.RegisterFactory("Microsoft.Data.SqlClient", SqlClientFactory.Instance);

        Directory.SetCurrentDirectory(AppDomain.CurrentDomain.BaseDirectory);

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

        var webApplicationBuilder = WebApplication.CreateBuilder(args);

        webApplicationBuilder.Host.UseSerilog();

        var configuration = webApplicationBuilder.Configuration;
        var services = webApplicationBuilder.Services;

        configuration
            .AddJsonFile(appsettingsPath)
            .AddUserSecrets<Program>()
            .AddEnvironmentVariables();

        var accessConnectionString = configuration.GetConnectionString("Access") ?? "Missing connection string 'Access'.";

        Log.Logger = new LoggerConfiguration()
            .ReadFrom.Configuration(configuration)
            .CreateLogger();

        var apiVersion1 = new ApiVersion(1, 0);

        services
            .AddApiVersioning(options =>
            {
                options.DefaultApiVersion = apiVersion1;
                options.ReportApiVersions = true;
                options.ApiVersionReader = new UrlSegmentApiVersionReader();
            })
            .AddApiExplorer(options =>
            {
                options.GroupNameFormat = "'v'VVV";
                options.SubstituteApiVersionInUrl = true;
            })
            .AddOpenApi(options =>
            {
                options.Document.AddSchemaTransformer((schema, _, _) =>
                {
                    schema.Title = schema.Title?.Replace("+", "_");
                    return Task.CompletedTask;
                });
            });

        var apiOptions = configuration.GetSection(ApiOptions.SectionName).Get<ApiOptions>() ?? new ApiOptions();

        // a single (comma-separated) string, e.g. "*" or "https://a.example.com,https://b.example.com", is accepted as well as an array
        var allowedCorsOrigins = apiOptions.AllowedCorsOrigins
            .Append(configuration.GetSection($"{ApiOptions.SectionName}:{nameof(ApiOptions.AllowedCorsOrigins)}").Value ?? string.Empty)
            .SelectMany(origins => origins.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var useForwardedHeaders =apiOptions.ForwardedHeaders.KnownProxies.Count > 0 || apiOptions.ForwardedHeaders.KnownNetworks.Count > 0;

        if (useForwardedHeaders)
        {
            webApplicationBuilder.Services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

                // only the configured proxies are trusted, never any caller
                options.KnownProxies.Clear();
                options.KnownIPNetworks.Clear();

                foreach (var proxy in apiOptions.ForwardedHeaders.KnownProxies)
                {
                    options.KnownProxies.Add(IPAddress.Parse(proxy));
                }

                foreach (var network in apiOptions.ForwardedHeaders.KnownNetworks)
                {
                    options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
                }
            });
        }

        services
            .AddCors(options =>
            {
                options.AddDefaultPolicy(builder =>
                {
                    if (allowedCorsOrigins.Contains("*"))
                    {
                        builder.AllowAnyOrigin();
                    }
                    else if (allowedCorsOrigins.Length > 0)
                    {
                        builder.WithOrigins(allowedCorsOrigins);
                    }
                    else if (webApplicationBuilder.Environment.IsDevelopment())
                    {
                        builder.AllowAnyOrigin();
                    }
                    else
                    {
                        Log.Warning("No '{Section}:{Property}' have been configured: cross-origin (browser) requests are refused.", ApiOptions.SectionName, nameof(ApiOptions.AllowedCorsOrigins));
                    }

                    builder
                        .AllowAnyMethod()
                        .AllowAnyHeader();
                });
            })
            .AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

                options.AddPolicy(RateLimiting.SignInPolicyName, httpContext =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = apiOptions.SignInRateLimitPermitLimit,
                            Window = apiOptions.SignInRateLimitWindow,
                            QueueLimit = 0
                        }));
            })
            .AddEndpointsApiExplorer();

        services
            .AddOptions<ApiOptions>().Bind(configuration.GetSection(ApiOptions.SectionName)).ValidateOnStart()
            .Services
            .AddOptions<AccessAuthenticationOptions>().Bind(configuration.GetSection(AccessAuthenticationOptions.SectionName)).ValidateOnStart()
            .Services
            .AddScoped<MessageDispatcher>()
            .AddSingleton<IEventSubscriptionPolicy, EventSubscriptionPolicy>()
            .AddScoped<IOAuthSignInService, OAuthSignInService>()
            .AddSingleton<IAuthenticatorEnrolmentService, AuthenticatorEnrolmentService>()
            .AddSingleton<IPendingSignInService, PendingSignInService>()
            .AddSingleton<IValidateOptions<AccessAuthenticationOptions>, AccessAuthenticationOptionsValidator>()
            .AddSingleton<IValidateOptions<ApiOptions>, ApiOptionsValidator>()
            .AddSingleton<IJwtService, JwtService>()
            .AddHttpClient()
            .AddSingleton<IPasswordGenerator, DefaultPasswordGenerator>()
            .AddSingleton<IValidateOptions<AccessOptions>, AccessOptionsEnvironmentValidator>()
            .AddSingleton<IValidateOptions<SqlServerStorageOptions>, IdKeySecretOptionsValidator>()
            .AddAccess(options =>
            {
                configuration.GetSection(AccessOptions.SectionName).Bind(options);
            })
            .UseSqlServer(options =>
            {
                options.ConnectionString = accessConnectionString;
            })
            .Services
            // as in `Shuttle.Access.Server`: a failing middleware (e.g. a projection failing on an event while the event
            // processor runs here) is otherwise only visible as the projection's `FailureCount`/`DeferredUntil`
            .AddMiddleware(options =>
            {
                options.MiddlewareFailed += (eventArgs, _) =>
                {
                    Log.Error(eventArgs.Exception, "[middleware failed] : type = '{MiddlewareType}'", eventArgs.MiddlewareType.FullName);
                    return Task.CompletedTask;
                };
            })
            .Services
            .AddPlugins(configuration, options =>
            {
                options.PluginFolder = Environment.GetEnvironmentVariable("PLUGINS_FOLDER") ?? options.PluginFolder;
                options.SettingsFolder = configurationFolder;
            })
            .AddHopper(options =>
            {
                configuration.GetSection(HopperOptions.SectionName).Bind(options);
            })
            .AddMessageHandlersFrom(typeof(Program).Assembly)
            .UseAccessSubscription(accessConnectionString)
            .AddSubscription<IdentityRoleAdded>()
            .AddSubscription<IdentityRoleRemoved>()
            .AddSubscription<RolePermissionAdded>()
            .AddSubscription<RolePermissionRemoved>()
            .AddSubscription<PermissionStatusSet>();

        var immediateConsistencyEnabled = configuration.GetValue<bool>($"{RecallOptions.SectionName}:EventProcessing:ImmediateConsistency:Enabled");

        var recallBuilder = services
            .AddRecall(options =>
            {
                configuration.GetSection(RecallOptions.SectionName).Bind(options);

                if (immediateConsistencyEnabled && 
                    !configuration.GetSection($"{RecallOptions.SectionName}:EventProcessing:AutoStart").Exists())
                {
                    options.EventProcessing.AutoStart = false;
                }
            })
            .UseSqlServerEventStorage(options =>
            {
                configuration.GetSection(SqlServerStorageOptions.SectionName).Bind(options);

                options.ConnectionString = accessConnectionString;
                options.Schema = "access";
            })
            .UseSqlServerEventProcessing()
            .AddProjection<ClientHandler>(ProjectionNames.Client)
            .AddProjection<IdentityHandler>(ProjectionNames.Identity)
            .AddProjection<PermissionHandler>(ProjectionNames.Permission)
            .AddProjection<RoleHandler>(ProjectionNames.Role)
            .AddProjection<TenantHandler>(ProjectionNames.Tenant)
            .AddProjection<TenantAccessHandler>(ProjectionNames.TenantAccess);

        if (immediateConsistencyEnabled)
        {
            recallBuilder = recallBuilder.RegisterPrimitiveEventSequencing();

            // Registered here, after `.UseSqlServerEventStorage()`/`.UseSqlServerEventProcessing()`, so that it
            // starts after their hosted services have created the event store/projection schema.
            recallBuilder.Services.AddHostedService<ConfigureApplicationHostedService>();
        }

        recallBuilder.Services
            .AddMediator()
            .AddParticipantsFrom(typeof(SessionRequest).Assembly)
            .Services
            .AddAccessAuthorization(options =>
            {
                configuration.GetSection(AccessAuthorizationOptions.SectionName).Bind(options);
            })
            // Shuttle.Access is the authority, so it resolves the session from the credential directly rather than
            // asking another deployment.  This is the only application that should do so.
            .UseSessionResolver<AccessSessionResolver>()
            .Services
            .AddOAuth(builder =>
            {
                configuration.GetSection(OAuthOptions.SectionName).Bind(builder.Options);

                builder.UseSqlServerOAuthGrantRepository();
            })
            .AddAccessAuthorizationServer(configuration);

        var app = webApplicationBuilder.Build();

        var versionSet = app.NewApiVersionSet()
            .HasApiVersion(apiVersion1)
            .ReportApiVersions()
            .Build();

        if (useForwardedHeaders)
        {
            app.UseForwardedHeaders();
        }

        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        app.UseCors();
        app.UseRateLimiter();

        // the authorization server (OpenIddict) handles its own endpoints (discovery, JSON Web Key Set, introspection,
        // revocation, and the validation of token requests) in the authentication middleware
        app.UseAuthentication();

        app.MapOpenApi().WithDocumentPerVersion();
        app.MapScalarApiReference(options =>
        {
            options
                .WithTitle("Shuttle Access API")
                .WithTheme(ScalarTheme.DeepSpace)
                .WithDefaultHttpClient(ScalarTarget.CSharp, ScalarClient.HttpClient);
        });

        app.UseAccessAuthorization();

        if (app.Services.GetRequiredService<IOptions<AuthorizationServerOptions>>().Value.Enabled)
        {
            app.UseSignInPageHeaders();

            app.MapConnectEndpoints();
            app.MapSignInEndpoints();
            app.MapRazorPages()
                .RequireRateLimiting(RateLimiting.SignInPolicyName);
        }

        app
            .MapAuthenticatorEndpoints(versionSet)
            .MapClientEndpoints(versionSet)
            .MapIdentityEndpoints(versionSet)
            .MapOAuthEndpoints(versionSet)
            .MapPermissionEndpoints(versionSet)
            .MapRoleEndpoints(versionSet)
            .MapServerEndpoints(versionSet)
            .MapSessionEndpoints(versionSet)
            .MapStatisticEndpoints(versionSet)
            .MapSubscriptionEndpoints(versionSet)
            .MapTenantAccessEndpoints(versionSet)
            .MapTenantAccessLogEndpoints(versionSet)
            .MapTenantEndpoints(versionSet);

        await app.RunAsync();
    }
}