using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Shuttle.Contract;
using static OpenIddict.Abstractions.OpenIddictConstants;
using Session = Shuttle.Access.Query.Session;

namespace Shuttle.Access.WebApi;

public static class SignInCookie
{
    public const string PasswordMethod = "pwd";
    public const string ExternalMethod = "ext";

    /// <summary>
    ///     A one-time password from an authenticator app (RFC 8176).
    /// </summary>
    public const string OneTimePasswordMethod = "otp";

    /// <summary>
    ///     More than one factor (RFC 8176).
    /// </summary>
    public const string MultiFactorMethod = "mfa";

    /// <summary>
    ///     The authentication methods (`amr`) of a password sign-in with the given second factor.
    /// </summary>
    public static string[] GetPasswordMethods(SecondFactorType secondFactor)
    {
        return secondFactor switch
        {
            SecondFactorType.Authenticator => [PasswordMethod, OneTimePasswordMethod, MultiFactorMethod],
            SecondFactorType.RecoveryCode => [PasswordMethod, MultiFactorMethod],
            _ => [PasswordMethod]
        };
    }

    /// <summary>
    ///     Remembers the interactive sign-in on the issuer's origin.  The cookie holds only the identity and its
    ///     session; every authorization request re-checks both.
    /// </summary>
    public static Task SignInAsync(HttpContext httpContext, Session session, string authenticationMethod, string? identityProvider = null)
    {
        return SignInAsync(httpContext, session, [Guard.AgainstEmpty(authenticationMethod)], identityProvider);
    }

    public static Task SignInAsync(HttpContext httpContext, Session session, IReadOnlyCollection<string> authenticationMethods, string? identityProvider = null)
    {
        Guard.AgainstNull(httpContext);
        Guard.AgainstNull(session);
        Guard.AgainstNull(authenticationMethods);

        var identity = new ClaimsIdentity(AuthorizationServerDefaults.SignInScheme, Claims.Name, Claims.Role);

        identity.AddClaim(new(Claims.Subject, session.IdentityId.ToString("D")));
        identity.AddClaim(new(Claims.Name, session.IdentityName));
        identity.AddClaim(new(AuthorizationServerDefaults.SessionIdClaim, session.Id.ToString("D")));
        foreach (var authenticationMethod in authenticationMethods)
        {
            identity.AddClaim(new(Claims.AuthenticationMethodReference, Guard.AgainstEmpty(authenticationMethod)));
        }

        if (!string.IsNullOrWhiteSpace(identityProvider))
        {
            identity.AddClaim(new(AuthorizationServerDefaults.IdentityProviderClaim, identityProvider));
        }

        return httpContext.SignInAsync(AuthorizationServerDefaults.SignInScheme, new(identity), new AuthenticationProperties
        {
            IssuedUtc = DateTimeOffset.UtcNow
        });
    }

    public static Guid? FindIdentityId(this ClaimsPrincipal principal)
    {
        return Guid.TryParse(principal.FindFirst(Claims.Subject)?.Value, out var value) ? value : null;
    }

    public static Guid? FindSessionId(this ClaimsPrincipal principal)
    {
        return Guid.TryParse(principal.FindFirst(AuthorizationServerDefaults.SessionIdClaim)?.Value, out var value) ? value : null;
    }

    /// <summary>
    ///     Only a local URL may be returned to, so that the sign-in can never be used to redirect elsewhere.
    /// </summary>
    public static string GetLocalReturnUrl(string? returnUrl)
    {
        return !string.IsNullOrWhiteSpace(returnUrl) &&
               returnUrl.StartsWith('/') &&
               !returnUrl.StartsWith("//", StringComparison.Ordinal) &&
               !returnUrl.StartsWith("/\\", StringComparison.Ordinal)
            ? returnUrl
            : AuthorizationServerDefaults.SignInPath;
    }
}
