using Microsoft.Extensions.Options;

namespace Shuttle.Access.WebApi;

public class AuthorizationServerOptionsValidator(IHostEnvironment hostEnvironment) : IValidateOptions<AuthorizationServerOptions>
{
    public ValidateOptionsResult Validate(string? name, AuthorizationServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!options.Enabled)
        {
            return ValidateOptionsResult.Success;
        }

        var failures = new List<string>();
        var development = options.Development;
        var section = AuthorizationServerOptions.SectionName;

        if (!Uri.TryCreate(options.Issuer, UriKind.Absolute, out var issuer))
        {
            failures.Add($"'{section}:{nameof(AuthorizationServerOptions.Issuer)}' must be an absolute URI.");
        }
        else if (issuer.Scheme != Uri.UriSchemeHttps && !(development.Enabled && development.AllowHttp))
        {
            failures.Add($"'{section}:{nameof(AuthorizationServerOptions.Issuer)}' must use 'https' unless '{section}:Development:AllowHttp' is enabled.");
        }

        if (development.Enabled && hostEnvironment.IsProduction())
        {
            failures.Add($"'{section}:Development:Enabled' may not be set in a production environment.");
        }

        if (!development.Enabled && (development.AllowHttp || development.UseDevelopmentCertificates || development.UseEphemeralKeys))
        {
            failures.Add($"'{section}:Development:AllowHttp', 'UseDevelopmentCertificates' and 'UseEphemeralKeys' require '{section}:Development:Enabled'.");
        }

        if (development.UseDevelopmentCertificates && development.UseEphemeralKeys)
        {
            failures.Add($"'{section}:Development:UseDevelopmentCertificates' and 'UseEphemeralKeys' may not both be set.");
        }

        if (!(development.Enabled && (development.UseDevelopmentCertificates || development.UseEphemeralKeys)))
        {
            if (options.SigningCertificates.Count == 0 || options.EncryptionCertificates.Count == 0)
            {
                failures.Add($"At least one certificate is required in each of '{section}:{nameof(AuthorizationServerOptions.SigningCertificates)}' and '{section}:{nameof(AuthorizationServerOptions.EncryptionCertificates)}'.");
            }

            foreach (var (certificates, propertyName) in new[]
                     {
                         (options.SigningCertificates, nameof(AuthorizationServerOptions.SigningCertificates)),
                         (options.EncryptionCertificates, nameof(AuthorizationServerOptions.EncryptionCertificates))
                     })
            {
                failures.AddRange(certificates.SelectMany(item => ValidateCertificate(item, $"{section}:{propertyName}")));

                if (certificates.Count > 0 && certificates.All(item => item.ActivateAt > DateTimeOffset.UtcNow))
                {
                    failures.Add($"At least one certificate in '{section}:{propertyName}' has to be active (no 'ActivateAt' in the future).");
                }
            }
        }

        if (!development.Enabled)
        {
            var dataProtection = options.DataProtection;
            var dataProtectionSection = $"{section}:{nameof(AuthorizationServerOptions.DataProtection)}";

            if (!dataProtection.PersistKeysToDatabase)
            {
                failures.Add($"'{dataProtectionSection}:{nameof(AuthorizationServerDataProtectionOptions.PersistKeysToDatabase)}' is required outside development, so that every instance shares the key ring.");
            }

            if (string.IsNullOrWhiteSpace(dataProtection.KeyVaultKeyIdentifier) == (dataProtection.Certificate == null))
            {
                failures.Add($"'{dataProtectionSection}' requires either a '{nameof(AuthorizationServerDataProtectionOptions.KeyVaultKeyIdentifier)}' or a '{nameof(AuthorizationServerDataProtectionOptions.Certificate)}' to protect the keys at rest, but not both.");
            }
        }

        if (!string.IsNullOrWhiteSpace(options.DataProtection.KeyVaultKeyIdentifier) &&
            !(Uri.TryCreate(options.DataProtection.KeyVaultKeyIdentifier, UriKind.Absolute, out var keyIdentifier) && keyIdentifier.Scheme == Uri.UriSchemeHttps))
        {
            failures.Add($"'{section}:DataProtection:{nameof(AuthorizationServerDataProtectionOptions.KeyVaultKeyIdentifier)}' must be an absolute 'https' URI.");
        }

        foreach (var certificate in new[] { options.DataProtection.Certificate }.OfType<CertificateOptions>().Concat(options.DataProtection.PreviousCertificates))
        {
            failures.AddRange(ValidateCertificate(certificate, $"{section}:DataProtection"));
        }

        if (string.IsNullOrWhiteSpace(options.DataProtection.ApplicationName))
        {
            failures.Add($"'{section}:DataProtection:{nameof(AuthorizationServerDataProtectionOptions.ApplicationName)}' is required.");
        }

        if (options.AccessTokenLifetime <= TimeSpan.Zero)
        {
            failures.Add($"'{section}:{nameof(AuthorizationServerOptions.AccessTokenLifetime)}' must be positive.");
        }
        else if (!development.Enabled && options.AccessTokenLifetime > TimeSpan.FromHours(1))
        {
            failures.Add($"'{section}:{nameof(AuthorizationServerOptions.AccessTokenLifetime)}' may not exceed 1 hour outside development.");
        }

        foreach (var (lifetime, propertyName) in new[]
                 {
                     (options.AuthorizationCodeLifetime, nameof(AuthorizationServerOptions.AuthorizationCodeLifetime)),
                     (options.IdentityTokenLifetime, nameof(AuthorizationServerOptions.IdentityTokenLifetime)),
                     (options.RefreshTokenLifetime, nameof(AuthorizationServerOptions.RefreshTokenLifetime))
                 })
        {
            if (lifetime <= TimeSpan.Zero)
            {
                failures.Add($"'{section}:{propertyName}' must be positive.");
            }
        }

        if (options.RefreshTokenReuseLeeway < TimeSpan.Zero)
        {
            failures.Add($"'{section}:{nameof(AuthorizationServerOptions.RefreshTokenReuseLeeway)}' may not be negative.");
        }

        if (string.IsNullOrWhiteSpace(options.SignIn.CookieName))
        {
            failures.Add($"'{section}:SignIn:{nameof(AuthorizationServerSignInOptions.CookieName)}' is required.");
        }

        if (options.PruneInterval < TimeSpan.Zero)
        {
            failures.Add($"'{section}:{nameof(AuthorizationServerOptions.PruneInterval)}' may not be negative.");
        }

        if (options.PruneAfter <= TimeSpan.Zero)
        {
            failures.Add($"'{section}:{nameof(AuthorizationServerOptions.PruneAfter)}' must be positive.");
        }

        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }

    private static IEnumerable<string> ValidateCertificate(CertificateOptions certificate, string section)
    {
        if (certificate.SourceCount != 1)
        {
            yield return $"Each certificate in '{section}' requires exactly one of a Key Vault certificate ('KeyVaultUri' and 'CertificateName'), a 'Path' or a 'Thumbprint'.";

            yield break;
        }

        if (!certificate.IsKeyVaultCertificate)
        {
            yield break;
        }

        if (!Uri.TryCreate(certificate.KeyVaultUri, UriKind.Absolute, out var keyVaultUri) || keyVaultUri.Scheme != Uri.UriSchemeHttps)
        {
            yield return $"The 'KeyVaultUri' of a certificate in '{section}' must be an absolute 'https' URI.";
        }

        if (string.IsNullOrWhiteSpace(certificate.CertificateName))
        {
            yield return $"A Key Vault certificate in '{section}' requires a 'CertificateName'.";
        }
    }
}
