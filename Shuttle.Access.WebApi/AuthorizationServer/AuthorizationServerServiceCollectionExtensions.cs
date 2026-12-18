using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Shuttle.Access.SqlServer;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Shuttle.Access.WebApi;

public static class AuthorizationServerServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        ///     Registers the OAuth2 / OpenID Connect authorization server (OpenIddict) when
        ///     `Shuttle:Access:AuthorizationServer:Enabled` is set: discovery, JSON Web Key Set, the authorization code
        ///     (with PKCE), refresh token and client credentials grants, userinfo, end-session, introspection and
        ///     revocation, and the interactive sign-in pages on the issuer's origin.
        /// </summary>
        public IServiceCollection AddAccessAuthorizationServer(IConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configuration);

            var section = configuration.GetSection(AuthorizationServerOptions.SectionName);
            var options = section.Get<AuthorizationServerOptions>() ?? new AuthorizationServerOptions();

            services.AddOptions<AuthorizationServerOptions>().Bind(section).ValidateOnStart();
            services.AddSingleton<IValidateOptions<AuthorizationServerOptions>, AuthorizationServerOptionsValidator>();

            services.TryAddScoped<IAuthorizationRevocationService, NullAuthorizationRevocationService>();
            services.TryAddScoped<ISessionTerminationService, SessionTerminationService>();

            if (!options.Enabled)
            {
                return services;
            }

            services.TryAddSingleton(TimeProvider.System);

            services.Replace(ServiceDescriptor.Scoped<IAuthorizationRevocationService, AuthorizationRevocationService>());

            var development = options.Development;
            var allowHttp = development.Enabled && development.AllowHttp;

            services.AddRazorPages();

            services.AddAuthentication()
                .AddCookie(AuthorizationServerDefaults.SignInScheme, cookieOptions =>
                {
                    // the `__Host-` prefix is only accepted by browsers over `https`
                    cookieOptions.Cookie.Name = allowHttp && options.SignIn.CookieName.StartsWith("__Host-", StringComparison.Ordinal)
                        ? options.SignIn.CookieName["__Host-".Length..]
                        : options.SignIn.CookieName;
                    cookieOptions.Cookie.HttpOnly = true;
                    cookieOptions.Cookie.Path = "/";
                    cookieOptions.Cookie.SameSite = SameSiteMode.Lax;
                    cookieOptions.Cookie.SecurePolicy = allowHttp ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
                    cookieOptions.LoginPath = AuthorizationServerDefaults.SignInPath;
                    cookieOptions.LogoutPath = AuthorizationServerDefaults.SignOutPath;
                    cookieOptions.SlidingExpiration = true;
                });

            services.AddOptions<CookieAuthenticationOptions>(AuthorizationServerDefaults.SignInScheme)
                .Configure<IOptions<AccessOptions>>((cookieOptions, accessOptions) =>
                {
                    cookieOptions.ExpireTimeSpan = accessOptions.Value.SessionDuration;
                });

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
                        .SetAuthorizationEndpointUris(ConnectEndpoints.AuthorizePath[1..])
                        .SetTokenEndpointUris(ConnectEndpoints.TokenPath[1..])
                        .SetUserInfoEndpointUris(ConnectEndpoints.UserInfoPath[1..])
                        .SetEndSessionEndpointUris(ConnectEndpoints.EndSessionPath[1..])
                        .SetIntrospectionEndpointUris("connect/introspect")
                        .SetRevocationEndpointUris("connect/revoke");

                    builder
                        .AllowAuthorizationCodeFlow()
                        .AllowRefreshTokenFlow()
                        .AllowClientCredentialsFlow()
                        .RequireProofKeyForCodeExchange();

                    builder.RegisterScopes(Scopes.OpenId, Scopes.Profile, Scopes.OfflineAccess, AccessScopes.Access);

                    builder
                        .SetAuthorizationCodeLifetime(options.AuthorizationCodeLifetime)
                        .SetAccessTokenLifetime(options.AccessTokenLifetime)
                        .SetIdentityTokenLifetime(options.IdentityTokenLifetime)
                        .SetRefreshTokenLifetime(options.RefreshTokenLifetime)
                        .SetRefreshTokenReuseLeeway(options.RefreshTokenReuseLeeway);

                    if (options.UseReferenceRefreshTokens)
                    {
                        builder.UseReferenceRefreshTokens();
                    }

                    // access tokens are signed JWTs that resource servers validate against the JSON Web Key Set
                    builder.DisableAccessTokenEncryption();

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

                    var aspNetCore = builder.UseAspNetCore()
                        .EnableAuthorizationEndpointPassthrough()
                        .EnableTokenEndpointPassthrough()
                        .EnableUserInfoEndpointPassthrough()
                        .EnableEndSessionEndpointPassthrough();

                    if (allowHttp)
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
