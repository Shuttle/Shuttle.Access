using Microsoft.Extensions.Options;
using Shuttle.Contract;
using Shuttle.Recall.SqlServer.Storage;

namespace Shuttle.Access.Hosting;

/// <summary>
///     Refuses to start a deployment without a secret for the event store keys.
/// </summary>
/// <remarks>
///     The secret is optional in `Shuttle.Recall`.  Without this check an application may start, but everything
///     that requires a key would fail, e.g. configuring the application or signing in.
/// </remarks>
public class IdKeySecretOptionsValidator : IValidateOptions<SqlServerStorageOptions>
{
    public ValidateOptionsResult Validate(string? name, SqlServerStorageOptions options)
    {
        Guard.AgainstNull(options);

        return string.IsNullOrWhiteSpace(options.IdKeySecret)
            ? ValidateOptionsResult.Fail($"'{SqlServerStorageOptions.SectionName}:{nameof(SqlServerStorageOptions.IdKeySecret)}' is required, and the web API and the server have to use the same value.")
            : ValidateOptionsResult.Success;
    }
}
