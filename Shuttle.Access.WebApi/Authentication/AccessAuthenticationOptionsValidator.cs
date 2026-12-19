using Microsoft.Extensions.Options;
using Shuttle.Contract;

namespace Shuttle.Access.WebApi;

public class AccessAuthenticationOptionsValidator : IValidateOptions<AccessAuthenticationOptions>
{
    public ValidateOptionsResult Validate(string? name, AccessAuthenticationOptions options)
    {
        Guard.AgainstNull(options);

        foreach (var issuerOptions in options.Issuers)
        {
            if (string.IsNullOrWhiteSpace(issuerOptions.JwksUri))
            {
                return ValidateOptionsResult.Fail("JwksUri is required.");
            }

            if (string.IsNullOrWhiteSpace(issuerOptions.Uri))
            {
                return ValidateOptionsResult.Fail("Uri is required.");
            }

            if (issuerOptions.IdentityNameClaimTypes.Count == 0)
            {
                return ValidateOptionsResult.Fail("At least one entry is required in 'IdentityNameClaimTypes'.");
            }

            if (!issuerOptions.LinkByName && string.IsNullOrWhiteSpace(issuerOptions.SubjectClaimType))
            {
                return ValidateOptionsResult.Fail($"Issuer '{issuerOptions.Uri}' does not link by name ('LinkByName' is 'false'), so 'SubjectClaimType' is required.");
            }

            if (issuerOptions.RequireMultiFactor && issuerOptions.MultiFactorAmrValues.Count == 0)
            {
                return ValidateOptionsResult.Fail($"Issuer '{issuerOptions.Uri}' requires multi-factor authentication, so at least one entry is required in 'MultiFactorAmrValues'.");
            }

            if (issuerOptions.RequireAudience && issuerOptions.Audiences.Count == 0)
            {
                return ValidateOptionsResult.Fail($"Issuer '{issuerOptions.Uri}' requires at least one entry in 'Audiences' (or set 'RequireAudience' to 'false' for an issuer that only issues tokens for Shuttle.Access).");
            }
        }

        return ValidateOptionsResult.Success;
    }
}
