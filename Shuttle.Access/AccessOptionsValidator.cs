using Microsoft.Extensions.Options;

namespace Shuttle.Access;

public class AccessOptionsValidator : IValidateOptions<AccessOptions>
{
    public const int MinimumPasswordHashIterations = 100_000;

    public ValidateOptionsResult Validate(string? name, AccessOptions options)
    {
        if (Guid.Empty == options.SystemTenantId)
        {
            return ValidateOptionsResult.Fail(string.Format(Resources.RequiredOptionMissing, nameof(options.SystemTenantId)));
        }

        if (string.IsNullOrEmpty(options.SystemTenantName))
        {
            return ValidateOptionsResult.Fail(string.Format(Resources.RequiredOptionMissing, nameof(options.SystemTenantName)));
        }

        if (options.PasswordHashIterations < MinimumPasswordHashIterations)
        {
            return ValidateOptionsResult.Fail(string.Format(Resources.OptionMinimumValue, nameof(options.PasswordHashIterations), MinimumPasswordHashIterations));
        }

        if (options.SignInMaxFailedAttempts < 1)
        {
            return ValidateOptionsResult.Fail(string.Format(Resources.OptionMinimumValue, nameof(options.SignInMaxFailedAttempts), 1));
        }

        if (options.SignInLockoutDuration <= TimeSpan.Zero)
        {
            return ValidateOptionsResult.Fail(string.Format(Resources.OptionMinimumValue, nameof(options.SignInLockoutDuration), TimeSpan.FromSeconds(1)));
        }

        if (string.IsNullOrWhiteSpace(options.Mfa.Issuer) || options.Mfa.Issuer.Contains(':'))
        {
            return ValidateOptionsResult.Fail($"'{nameof(AccessOptions.Mfa)}:{nameof(MfaOptions.Issuer)}' is required and may not contain a colon.");
        }

        if (options.Mfa.RecoveryCodeCount is < 1 or > 20)
        {
            return ValidateOptionsResult.Fail($"'{nameof(AccessOptions.Mfa)}:{nameof(MfaOptions.RecoveryCodeCount)}' has to be between 1 and 20.");
        }

        if (options.Mfa.TimeStepTolerance is < 0 or > 2)
        {
            return ValidateOptionsResult.Fail($"'{nameof(AccessOptions.Mfa)}:{nameof(MfaOptions.TimeStepTolerance)}' has to be between 0 and 2.");
        }

        foreach (var seedClient in options.ClientRegistration.SeedClients)
        {
            if (!Client.IsValidClientId(seedClient.ClientId))
            {
                return ValidateOptionsResult.Fail(string.Format(Resources.ClientIdInvalidException, seedClient.ClientId));
            }

            if (seedClient.ClientType == ClientType.Public && !string.IsNullOrEmpty(seedClient.Secret))
            {
                return ValidateOptionsResult.Fail(string.Format(Resources.ClientConfigurationException, seedClient.ClientId, Resources.ClientPublicCredentialNotAllowed));
            }
        }

        if (options.ClientRegistration.SeedClients.GroupBy(item => item.ClientId, StringComparer.Ordinal).Any(group => group.Count() > 1))
        {
            return ValidateOptionsResult.Fail(Resources.SeedClientDuplicateException);
        }

        return ValidateOptionsResult.Success;
    }
}