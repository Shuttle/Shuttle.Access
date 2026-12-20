using System.Globalization;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Core;
using Shuttle.Access.SqlServer;

namespace Shuttle.Access.WebApi;

/// <summary>
///     Verifies client secrets with Shuttle.Access's own <see cref="IHashingService" />, since the client projection
///     writes the secret hash produced by <see cref="IHashingService.HashPassword" /> verbatim, and refuses a secret that
///     has expired.
/// </summary>
public class AccessApplicationManager<TApplication>(
    IOpenIddictApplicationCache<TApplication> cache,
    ILogger<OpenIddictApplicationManager<TApplication>> logger,
    IOptionsMonitor<OpenIddictCoreOptions> options,
    IOpenIddictApplicationStore<TApplication> store,
    IHashingService hashingService,
    TimeProvider timeProvider)
    : OpenIddictApplicationManager<TApplication>(cache, logger, options, store) where TApplication : class
{
    protected override ValueTask<string> ObfuscateClientSecretAsync(string secret, CancellationToken cancellationToken = default)
    {
        return ValueTask.FromResult(Convert.ToBase64String(hashingService.HashPassword(secret)));
    }

    public override async ValueTask<bool> ValidateClientSecretAsync(TApplication application, string secret, CancellationToken cancellationToken = default)
    {
        var properties = await GetPropertiesAsync(application, cancellationToken);

        if (properties.TryGetValue(ClientApplicationExtensions.SecretExpiresAtProperty, out var value) &&
            DateTimeOffset.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var expiresAt) &&
            expiresAt <= timeProvider.GetUtcNow())
        {
            return false;
        }

        return await base.ValidateClientSecretAsync(application, secret, cancellationToken);
    }

    protected override ValueTask<bool> ValidateClientSecretAsync(string secret, string comparand, CancellationToken cancellationToken = default)
    {
        try
        {
            return ValueTask.FromResult(hashingService.VerifyPassword(Convert.FromBase64String(comparand), secret) != PasswordVerificationResult.Failed);
        }
        catch (FormatException)
        {
            return ValueTask.FromResult(false);
        }
    }
}
