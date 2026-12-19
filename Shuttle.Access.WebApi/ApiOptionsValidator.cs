using Microsoft.Extensions.Options;
using Shuttle.Contract;

namespace Shuttle.Access.WebApi;

public class ApiOptionsValidator : IValidateOptions<ApiOptions>
{
    public ValidateOptionsResult Validate(string? name, ApiOptions options)
    {
        Guard.AgainstNull(options);

        foreach (var (provider, signInOptions) in options.OAuthSignIn)
        {
            // without a subject an account can be matched by name only
            if (!signInOptions.LinkByName && string.IsNullOrWhiteSpace(signInOptions.SubjectPropertyName))
            {
                return ValidateOptionsResult.Fail($"OAuth provider '{provider}' does not link by name ('{nameof(ApiOptions.OAuthSignInOptions.LinkByName)}' is 'false'), so '{nameof(ApiOptions.OAuthSignInOptions.SubjectPropertyName)}' is required.");
            }
        }

        return ValidateOptionsResult.Success;
    }
}
