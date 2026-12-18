using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Shuttle.Contract;

namespace Shuttle.Access;

public static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public AccessBuilder AddAccess(Action<AccessOptions>? configureOptions = null)
        {
            Guard.AgainstNull(services);

            var builder = new AccessBuilder(services);

            services.AddOptions<AccessOptions>().Configure(options =>
            {
                configureOptions?.Invoke(options);
            }).ValidateOnStart();

            services.AddSingleton<IValidateOptions<AccessOptions>, AccessOptionsValidator>();

            // `AddDistributedMemoryCache` only registers an `IDistributedCache` when none has been registered, so a
            // shared cache (SQL Server, Redis) registered by the host is used for lockout across instances.
            services.AddDistributedMemoryCache();
            services.TryAddSingleton<IClientSecretGenerator, ClientSecretGenerator>();
            services.TryAddSingleton<IHashingService, HashingService>();
            services.TryAddSingleton<ISignInLockout, SignInLockout>();
            services.TryAddSingleton<ITotpService, TotpService>();

            return builder;
        }
    }
}