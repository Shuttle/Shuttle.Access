using System.Diagnostics.CodeAnalysis;
using System.Security.Claims;

namespace Shuttle.Access.AspNetCore;

/// <summary>
///     Validates an access token issued by the Shuttle.Access authorization server in-process.
/// </summary>
public interface IAccessTokenValidator
{
    /// <summary>
    ///     Whether the (not yet validated) token claims to come from the Shuttle.Access authorization server.
    /// </summary>
    Task<bool> IsAccessTokenAsync(string token, CancellationToken cancellationToken = default);

    Task<AccessTokenValidationResult> ValidateAsync(string token, CancellationToken cancellationToken = default);
}

public class AccessTokenValidationResult
{
    private AccessTokenValidationResult(ClaimsIdentity? identity, string failureMessage)
    {
        Identity = identity;
        FailureMessage = failureMessage;
    }

    public string FailureMessage { get; }
    public ClaimsIdentity? Identity { get; }
    [MemberNotNullWhen(true, nameof(Identity))]
    public bool IsValid => Identity != null;

    public static AccessTokenValidationResult Failure(string message)
    {
        return new(null, message);
    }

    public static AccessTokenValidationResult Success(ClaimsIdentity identity)
    {
        return new(identity, string.Empty);
    }
}
