using Microsoft.IdentityModel.Tokens;

namespace Shuttle.Access.WebApi;

public interface IJwtService
{
    /// <summary>
    ///     Who the (validated) token identifies, or null when no issuer is configured for it.
    /// </summary>
    ValueTask<JwtIdentity?> GetIdentityAsync(string token);

    Task<TokenValidationResult> ValidateTokenAsync(string token);
}

/// <param name="IssuerOptions">The options of the issuer of the token.</param>
/// <param name="Name">The identity name (the first of the issuer's `IdentityNameClaimTypes` present); empty without one.</param>
/// <param name="Subject">The stable identifier of the subject (the issuer's `SubjectClaimType`); empty without one.</param>
/// <param name="AuthenticationMethods">The `amr` values of the token.</param>
public record JwtIdentity(IssuerOptions IssuerOptions, string Name, string Subject, IReadOnlyList<string> AuthenticationMethods);
