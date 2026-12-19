using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Shuttle.Contract;

namespace Shuttle.Access.WebApi;

/// <summary>
///     Keeps the pending sign-in in a short-lived, encrypted cookie that only the sign-in page reads.
/// </summary>
public class PendingSignInService(IDataProtectionProvider dataProtectionProvider) : IPendingSignInService
{
    public const string CookieName = "Shuttle.Access.SignIn.Pending";
    public const string Purpose = "Shuttle.Access.SignIn.Pending.v2";

    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    private readonly ITimeLimitedDataProtector _dataProtector = Guard.AgainstNull(dataProtectionProvider).CreateProtector(Purpose).ToTimeLimitedDataProtector();

    public void Clear(HttpContext httpContext)
    {
        Guard.AgainstNull(httpContext).Response.Cookies.Delete(CookieName, GetCookieOptions(httpContext));
    }

    public PendingSignIn? Find(HttpContext httpContext)
    {
        if (!Guard.AgainstNull(httpContext).Request.Cookies.TryGetValue(CookieName, out var value) || string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string payload;

        try
        {
            payload = _dataProtector.Unprotect(value);
        }
        catch (CryptographicException)
        {
            // tampered with or expired
            return null;
        }

        return string.IsNullOrWhiteSpace(payload) ? null : new(payload);
    }

    public void Start(HttpContext httpContext, string identityName)
    {
        Guard.AgainstNull(httpContext);
        Guard.AgainstEmpty(identityName);

        var options = GetCookieOptions(httpContext);

        options.MaxAge = Lifetime;

        httpContext.Response.Cookies.Append(CookieName, _dataProtector.Protect(identityName, Lifetime), options);
    }

    private static CookieOptions GetCookieOptions(HttpContext httpContext)
    {
        return new()
        {
            HttpOnly = true,
            IsEssential = true,
            Path = AuthorizationServerDefaults.SignInPath,
            SameSite = SameSiteMode.Strict,
            Secure = httpContext.Request.IsHttps
        };
    }
}
