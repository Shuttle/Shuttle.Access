using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Shuttle.Contract;

namespace Shuttle.Access.TenantAccess;

public class TenantAccessBuilder(IServiceCollection services)
{
    public IServiceCollection Services { get; } = Guard.AgainstNull(services);
    public OptionsBuilder<TenantAccessApplicationOptions> Options => Services.AddOptions<TenantAccessApplicationOptions>();

    /// <summary>
    ///     Replaces the default <see cref="RequiredTenantAccessGrantPolicy" />, e.g. for a tenant in which there is nobody yet who
    ///     could give access.
    /// </summary>
    public TenantAccessBuilder UseGrantPolicy<T>() where T : class, ITenantAccessGrantPolicy
    {
        Services.Replace(ServiceDescriptor.Scoped<ITenantAccessGrantPolicy, T>());

        return this;
    }

    /// <summary>
    ///     Replaces the default <see cref="TenantAccessResolver" />, for an application with further rules about the tenants that
    ///     may be used.  It has to call <see cref="ITenantAccessService.IsAllowedAsync" /> for a tenant other than that of the
    ///     session.
    /// </summary>
    public TenantAccessBuilder UseResolver<T>() where T : class, ITenantAccessResolver
    {
        Services.Replace(ServiceDescriptor.Scoped<ITenantAccessResolver, T>());

        return this;
    }

    /// <summary>
    ///     Adds <see cref="ITenantAccessEmergencyService" />, and the alert for reviews that are overdue.
    /// </summary>
    public TenantAccessBuilder UseEmergencyAccess<T>() where T : class, ITenantAccessAlertService
    {
        Services.Replace(ServiceDescriptor.Scoped<ITenantAccessAlertService, T>());
        Services.TryAddScoped<ITenantAccessEmergencyService, TenantAccessEmergencyService>();
        Services.TryAddScoped<ITenantAccessReviewAlertService, TenantAccessReviewAlertService>();
        Services.AddHostedService<TenantAccessReviewAlertHostedService>();

        return this;
    }
}
