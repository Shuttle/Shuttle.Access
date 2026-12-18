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

            failures.AddRange(options.SigningCertificates.Concat(options.EncryptionCertificates)
                .Where(item => string.IsNullOrWhiteSpace(item.Path) == string.IsNullOrWhiteSpace(item.Thumbprint))
                .Select(_ => $"Each certificate in '{section}' requires either a 'Path' or a 'Thumbprint', but not both."));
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
}
