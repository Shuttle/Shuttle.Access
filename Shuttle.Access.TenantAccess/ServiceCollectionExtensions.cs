using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Shuttle.Contract;

namespace Shuttle.Access.TenantAccess;

public static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        ///     Requires a grant, which is kept by Shuttle.Access, before a session in the system tenant may use the data of
        ///     another tenant.  `AddAccessAuthorization` and `AddAccessClient` have to be called as well.  When there are any
        ///     <see cref="TenantAccessApplicationOptions.MessageTypes" />, call it after `AddHopper`, so that the bus has been
        ///     started, and the inbox exists, before the subscription is registered.
        /// </summary>
        public TenantAccessBuilder AddTenantAccess(Action<TenantAccessApplicationOptions>? configureOptions = null)
        {
            Guard.AgainstNull(services);

            services.AddOptions<AccessOptions>();
            services.AddOptions<TenantAccessApplicationOptions>()
                .Configure(options =>
                {
                    configureOptions?.Invoke(options);
                })
                .ValidateOnStart();

            services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<TenantAccessApplicationOptions>, TenantAccessApplicationOptionsValidator>());
            services.TryAddScoped<ITenantAccessClient, TenantAccessClient>();
            services.TryAddScoped<ITenantAccessGrantPolicy, RequiredTenantAccessGrantPolicy>();
            services.TryAddScoped<ITenantAccessResolver, TenantAccessResolver>();
            services.TryAddScoped<ITenantAccessService, TenantAccessService>();
            services.AddHostedService<TenantAccessRegistrationHostedService>();

            return new(services);
        }
    }
}
