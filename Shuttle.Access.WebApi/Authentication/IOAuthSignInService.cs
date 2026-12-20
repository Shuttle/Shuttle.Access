using System.Text.Json;
using Shuttle.Access.Application;

namespace Shuttle.Access.WebApi;

/// <summary>
///     Signs in an account at an upstream (Shuttle.OAuth) provider: finds the identity that the account is linked to (or,
///     when the provider may link by name, the one with the name it reports), registers an unknown identity when
///     `ApiOptions.OAuthRegisterUnknownIdentities` is set, and requests the session.
/// </summary>
public interface IOAuthSignInService
{
    /// <param name="provider">The name of the provider, as in `Shuttle:OAuth:Providers`.</param>
    /// <param name="identityName">The name that the provider reports (`Data.IdentityPropertyName`).</param>
    /// <param name="data">The provider's user data, from which the subject is read (`OAuthSignIn:{provider}:SubjectPropertyName`).</param>
    /// <param name="application">The application that the session is requested for.</param>
    Task<OAuthSignInResult> SignInAsync(string provider, string identityName, JsonElement data, string application, CancellationToken cancellationToken = default);
}

/// <param name="SessionRequest">The session request, unless the sign-in is forbidden.</param>
/// <param name="RegistrationRequested">Whether the identity was unknown, and its registration has been requested.</param>
public record OAuthSignInResult(SessionRequest? SessionRequest, bool RegistrationRequested)
{
    /// <summary>
    ///     The account may not be used to sign in, and no identity was registered for it.
    /// </summary>
    public bool Forbidden => SessionRequest == null;
}
