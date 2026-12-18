namespace Shuttle.Access.WebApi;

/// <summary>
///     Remembers, between the password and the second factor of the interactive sign-in, that the password of an
///     identity has been verified.  Nothing is signed in until the second factor has been verified as well.
/// </summary>
public interface IPendingSignInService
{
    void Clear(HttpContext httpContext);
    PendingSignIn? Find(HttpContext httpContext);
    void Start(HttpContext httpContext, string identityName, bool enrolmentRequired);
}

public record PendingSignIn(string IdentityName, bool EnrolmentRequired);
