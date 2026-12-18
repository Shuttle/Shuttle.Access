using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Shuttle.Access.SqlServer;

namespace Shuttle.Access.WebApi;

public static class AuthorizationServerServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        ///     Registers the OAuth2 / OpenID Connect authorization server (OpenIddict) when
        ///     `Shuttle:Access:AuthorizationServer:Enabled` is set: discovery, JSON Web Key Set, the client credentials grant
        ///     at `/connect/token`, introspection and revocation.
        /// </summary>
        public IServiceCollection AddAccessAuthorizationServer(IConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configuration);

            var section = configuration.GetSection(AuthorizationServerOptions.SectionName);
            var options = section.Get<AuthorizationServerOptions>() ?? new AuthorizationServerOptions();

            services.AddOptions<AuthorizationServerOptions>().Bind(section).ValidateOnStart();
            services.AddSingleton<IValidateOptions<AuthorizationServerOptions>, AuthorizationServerOptionsValidator>();

            if (!options.Enabled)
            {
                return services;
            }

            services.TryAddSingleton(TimeProvider.System);

            services.AddOpenIddict()
                .AddCore(builder =>
                {
                    builder.UseEntityFrameworkCore()
                        .UseDbContext<AccessDbContext>()
                        .ReplaceDefaultEntities<Guid>();

                    builder.ReplaceApplicationManager(typeof(AccessApplicationManager<>));
                })
                .AddServer(builder =>
                {
                    // invalid values are reported by `AuthorizationServerOptionsValidator` when the host starts
                    if (Uri.TryCreate(options.Issuer, UriKind.Absolute, out var issuer))
                    {
                        builder.SetIssuer(issuer);
                    }

                    builder
                        .SetTokenEndpointUris("connect/token")
                        .SetIntrospectionEndpointUris("connect/introspect")
                        .SetRevocationEndpointUris("connect/revoke");

                    builder.AllowClientCredentialsFlow();

                    builder.RegisterScopes(AccessScopes.Access);

                    builder.SetAccessTokenLifetime(options.AccessTokenLifetime);

                    // access tokens are signed JWTs that resource servers validate against the JSON Web Key Set
                    builder.DisableAccessTokenEncryption();

                    var development = options.Development;

                    if (development.Enabled && development.UseDevelopmentCertificates)
                    {
                        builder.AddDevelopmentSigningCertificate().AddDevelopmentEncryptionCertificate();
                    }
                    else if (development.Enabled && development.UseEphemeralKeys)
                    {
                        builder.AddEphemeralSigningKey().AddEphemeralEncryptionKey();
                    }
                    else
                    {
                        foreach (var certificate in options.SigningCertificates)
                        {
                            builder.AddSigningCertificate(certificate.Load());
                        }

                        foreach (var certificate in options.EncryptionCertificates)
                        {
                            builder.AddEncryptionCertificate(certificate.Load());
                        }
                    }

                    var aspNetCore = builder.UseAspNetCore().EnableTokenEndpointPassthrough();

                    if (development.Enabled && development.AllowHttp)
                    {
                        aspNetCore.DisableTransportSecurityRequirement();
                    }
                })
                .AddValidation(builder =>
                {
                    builder.UseLocalServer();
                    builder.AddAudiences(AccessScopes.Resource);
                    builder.UseAspNetCore();
                });

            services.AddHostedService<TokenPruningHostedService>();

            return services;
        }
    }
}
