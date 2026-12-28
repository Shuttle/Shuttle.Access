using Microsoft.Extensions.Options;
using Shuttle.Contract;

namespace Shuttle.Access.TenantAccess;

public class TenantAccessApplicationOptionsValidator : IValidateOptions<TenantAccessApplicationOptions>
{
    public ValidateOptionsResult Validate(string? name, TenantAccessApplicationOptions options)
    {
        Guard.AgainstNull(options);

        if (string.IsNullOrWhiteSpace(options.Application))
        {
            return ValidateOptionsResult.Fail($"Option '{nameof(options.Application)}' is required.");
        }

        if (!Enum.IsDefined(options.Mode))
        {
            return ValidateOptionsResult.Fail($"Option '{nameof(options.Mode)}' is not valid.");
        }

        if (options.Scopes.Count == 0)
        {
            return ValidateOptionsResult.Fail($"Option '{nameof(options.Scopes)}' requires at least one scope.");
        }

        // Shuttle.Access would refuse these, and there would be no access until that is noticed
        foreach (var scope in options.Scopes)
        {
            try
            {
                if (TenantAccessApplication.GetName(scope.Name) != options.Application)
                {
                    return ValidateOptionsResult.Fail($"Scope '{scope.Name}' does not belong to application '{options.Application}'.");
                }
            }
            catch (ArgumentException ex)
            {
                return ValidateOptionsResult.Fail(ex.Message);
            }

            if (string.IsNullOrWhiteSpace(scope.Description))
            {
                return ValidateOptionsResult.Fail($"Scope '{scope.Name}' requires a description.");
            }
        }

        return ValidateOptionsResult.Success;
    }
}
