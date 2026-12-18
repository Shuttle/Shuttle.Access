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

        return ValidateOptionsResult.Success;
    }
}