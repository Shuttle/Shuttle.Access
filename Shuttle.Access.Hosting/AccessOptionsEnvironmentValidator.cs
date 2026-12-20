using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Shuttle.Contract;

namespace Shuttle.Access.Hosting;

/// <summary>
///     Refuses to start a production deployment that still uses the well-known default system administrator password.
/// </summary>
/// <remarks>
///     The configured password is only applied when the system administrator is first registered, but a production
///     deployment must never be one database reset away from a publicly known administrator credential.
/// </remarks>
public class AccessOptionsEnvironmentValidator(IHostEnvironment hostEnvironment) : IValidateOptions<AccessOptions>
{
    public const string DefaultSystemAdministratorPassword = "shuttle-admin";

    public ValidateOptionsResult Validate(string? name, AccessOptions options)
    {
        Guard.AgainstNull(options);

        if (!Guard.AgainstNull(hostEnvironment).IsProduction())
        {
            return ValidateOptionsResult.Success;
        }

        if (string.IsNullOrWhiteSpace(options.SystemAdministratorPassword) ||
            options.SystemAdministratorPassword.Equals(DefaultSystemAdministratorPassword, StringComparison.Ordinal))
        {
            return ValidateOptionsResult.Fail($"'{AccessOptions.SectionName}:{nameof(AccessOptions.SystemAdministratorPassword)}' must be set to a non-default value in a production environment.");
        }

        if (options.ClientRegistration.AllowHttpRedirectUris)
        {
            return ValidateOptionsResult.Fail($"'{AccessOptions.SectionName}:{nameof(AccessOptions.ClientRegistration)}:{nameof(ClientRegistrationOptions.AllowHttpRedirectUris)}' may not be enabled in a production environment.");
        }

        var seedClientWithSecret = options.ClientRegistration.SeedClients.FirstOrDefault(item => !string.IsNullOrEmpty(item.Secret));

        if (seedClientWithSecret != null)
        {
            return ValidateOptionsResult.Fail($"Seed client '{seedClientWithSecret.ClientId}' has a fixed secret, which is not allowed in a production environment.");
        }

        return ValidateOptionsResult.Success;
    }
}
