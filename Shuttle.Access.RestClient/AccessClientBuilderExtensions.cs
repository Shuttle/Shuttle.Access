using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shuttle.Contract;

namespace Shuttle.Access.RestClient;

public static class AccessClientBuilderExtensions
{
    extension(AccessClientBuilder accessClientBuilder)
    {
        /// <summary>
        ///     Authenticates this application against the Shuttle.Access web API using a JWT bearer token that it
        ///     obtains for itself.
        /// </summary>
        public AccessClientBuilder UseBearerAuthenticationProvider(Action<BearerAuthenticationInterceptorOptions> configureOptions)
        {
            var services = Guard.AgainstNull(accessClientBuilder).Services;

            services.AddSingleton<IAuthenticationInterceptor, BearerAuthenticationInterceptor>();
            services.Configure(configureOptions);

            return accessClientBuilder;
        }

        /// <summary>
        ///     Authenticates this application against the Shuttle.Access web API as an OAuth2 client, using the
        ///     `client_credentials` grant of the Shuttle.Access authorization server.  The client acts as the identity
        ///     assigned to it, so its permissions come from that identity's roles.
        /// </summary>
        public AccessClientBuilder UseClientCredentialsAuthenticationProvider(Action<ClientCredentialsAuthenticationInterceptorOptions> configureOptions)
        {
            var services = Guard.AgainstNull(accessClientBuilder).Services;

            services.AddHttpClient(ClientCredentialsAuthenticationInterceptor.HttpClientName);
            services.AddSingleton<IAuthenticationInterceptor, ClientCredentialsAuthenticationInterceptor>();
            services.AddOptions<ClientCredentialsAuthenticationInterceptorOptions>().Configure(configureOptions).ValidateOnStart();

            services.AddSingleton<IValidateOptions<ClientCredentialsAuthenticationInterceptorOptions>, ClientCredentialsAuthenticationInterceptorOptionsValidator>();

            return accessClientBuilder;
        }

        /// <summary>
        ///     Authenticates this application against the Shuttle.Access web API using its own identity name and
        ///     password.
        /// </summary>
        public AccessClientBuilder UsePasswordAuthenticationProvider(Action<PasswordAuthenticationInterceptorOptions> configureOptions)
        {
            var services = Guard.AgainstNull(accessClientBuilder).Services;

            services.AddHttpClient<IAuthenticationInterceptor, PasswordAuthenticationInterceptor>("PasswordAuthenticationProvider");
            services.Configure(configureOptions);

            services.AddSingleton<IValidateOptions<PasswordAuthenticationInterceptorOptions>, PasswordAuthenticationInterceptorOptionsValidator>();

            return accessClientBuilder;
        }
    }
}
