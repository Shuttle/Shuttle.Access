using Microsoft.Extensions.Options;

namespace Shuttle.Access.RestClient;

public class ClientCredentialsAuthenticationInterceptorOptionsValidator : IValidateOptions<ClientCredentialsAuthenticationInterceptorOptions>
{
    public ValidateOptionsResult Validate(string? name, ClientCredentialsAuthenticationInterceptorOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.ClientId))
        {
            return ValidateOptionsResult.Fail(string.Format(Resources.OptionMissingException, nameof(options.ClientId)));
        }

        if (string.IsNullOrWhiteSpace(options.ClientSecret))
        {
            return ValidateOptionsResult.Fail(string.Format(Resources.OptionMissingException, nameof(options.ClientSecret)));
        }

        if (!string.IsNullOrWhiteSpace(options.TokenEndpoint) && !Uri.TryCreate(options.TokenEndpoint, UriKind.Absolute, out _))
        {
            return ValidateOptionsResult.Fail($"'{nameof(options.TokenEndpoint)}' must be an absolute URI.");
        }

        return ValidateOptionsResult.Success;
    }
}
