using System.Reflection;
using Asp.Versioning;
using Asp.Versioning.Builder;
using Microsoft.Extensions.Options;
using Shuttle.Access.WebApi.Contracts.v1;
using Shuttle.Contract;

namespace Shuttle.Access.WebApi;

public static class ServerEndpoints
{
    public static WebApplication MapServerEndpoints(this WebApplication app, ApiVersionSet versionSet)
    {
        var apiVersion1 = new ApiVersion(1, 0);

        app.MapGet("/v{version:apiVersion}/server/configuration", (IOptions<AccessOptions> accessOptions, IOptions<ApiOptions> apiOptions, IOptions<AuthorizationServerOptions> authorizationServerOptions) =>
            {
                var version = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);

                return new ServerConfiguration
                {
                    Version = $"{version.Major}.{version.Minor}.{version.Build}",
                    AllowPasswordAuthentication = apiOptions.Value.AllowPasswordAuthentication,
                    SystemTenantId = accessOptions.Value.SystemTenantId,
                    AuthorizationServerIssuer = authorizationServerOptions.Value.Enabled ? authorizationServerOptions.Value.Issuer : null
                };
            })
            .WithTags("Server")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1);

        return app;
    }
}