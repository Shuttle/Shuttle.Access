using System.Text.Json;
using Microsoft.Extensions.Options;
using Shuttle.Access.Application;
using Shuttle.Contract;
using Shuttle.Mediator;
using Shuttle.OAuth;

namespace Shuttle.Access.WebApi;

/// <summary>
///     The non-page parts of the interactive sign-in: signing in through an upstream (OAuth) provider and the
///     stylesheet of the sign-in pages.
/// </summary>
public static class SignInEndpoints
{
    private const string ReturnUrlKey = "ReturnUrl";

    // served from here (rather than from static files) so that the pages need nothing but the web API's own assembly;
    // the content security policy of the pages allows styles from this origin only
    private const string Stylesheet = """
        :root { color-scheme: light dark; --accent: #f97316; --border: #d4d4d8; --muted: #71717a; }
        * { box-sizing: border-box; }
        body { margin: 0; min-height: 100vh; display: flex; align-items: center; justify-content: center; font-family: system-ui, -apple-system, "Segoe UI", Roboto, sans-serif; background: Canvas; color: CanvasText; }
        main { width: 100%; max-width: 24rem; margin: 2rem 1rem; border: 1px solid var(--border); border-top: 4px solid var(--accent); border-radius: 0.75rem; padding: 2rem; }
        h1 { font-size: 1.25rem; margin: 0 0 0.25rem; }
        p { margin: 0.5rem 0; }
        .muted { color: var(--muted); font-size: 0.875rem; }
        .error { border: 1px solid #dc2626; color: #dc2626; border-radius: 0.5rem; padding: 0.5rem 0.75rem; margin: 1rem 0; font-size: 0.875rem; }
        label { display: block; font-size: 0.875rem; margin: 1rem 0 0.25rem; }
        input[type=text], input[type=password] { width: 100%; padding: 0.625rem 0.75rem; border: 1px solid var(--border); border-radius: 0.5rem; font: inherit; background: Field; color: FieldText; }
        input[readonly] { background: transparent; color: var(--muted); }
        button, .button { display: block; width: 100%; margin-top: 1.25rem; padding: 0.625rem 0.75rem; border: 0; border-radius: 0.5rem; font: inherit; font-weight: 600; text-align: center; text-decoration: none; cursor: pointer; background: var(--accent); color: #fff; }
        .secondary { background: transparent; color: CanvasText; border: 1px solid var(--border); margin-top: 0.75rem; }
        .separator { display: flex; align-items: center; gap: 0.75rem; margin: 1.5rem 0 0.5rem; color: var(--muted); font-size: 0.75rem; text-transform: uppercase; }
        .separator::before, .separator::after { content: ""; flex: 1; border-top: 1px solid var(--border); }
        ul { padding-left: 1.25rem; }
        details { margin: 0.5rem 0; font-size: 0.875rem; }
        """;

    private static async Task<IResult> Callback(HttpContext httpContext, IOptions<OAuthOptions> oauthOptions, IOAuthService oauthService, IOAuthGrantRepository oauthGrantRepository, IOAuthSignInService oauthSignInService, IOptions<ApiOptions> apiOptions, ILogger<OAuthGrant> logger, string? state, string? code, string? error, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(error) || string.IsNullOrWhiteSpace(code) || !Guid.TryParse(state, out var grantId))
        {
            return Failed();
        }

        OAuthGrant grant;
        JsonElement data;
        string identityName;

        try
        {
            grant = await oauthGrantRepository.GetAsync(grantId, cancellationToken);

            data = await oauthService.GetDataAsync<JsonElement>(grant, code, cancellationToken);
            var propertyName = oauthOptions.Value.GetProviderOptions(grant.ProviderName).Data.IdentityPropertyName;

            identityName = string.IsNullOrWhiteSpace(propertyName) ? string.Empty : data.GetProperty(propertyName).ToString();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The upstream sign-in could not be completed.");

            return Failed();
        }

        if (string.IsNullOrWhiteSpace(identityName))
        {
            return Failed();
        }

        var signIn = await oauthSignInService.SignInAsync(grant.ProviderName, identityName, data, AuthorizationServerDefaults.SignInApplication, cancellationToken);

        // a forbidden sign-in fails in the same way as any other, so that the response does not show why
        if (signIn.Forbidden || !signIn.SessionRequest!.HasSession)
        {
            return Failed(signIn.RegistrationRequested ? "registered" : "failed");
        }

        await SignInCookie.SignInAsync(httpContext, signIn.SessionRequest.Session, SignInCookie.ExternalMethod, grant.ProviderName);

        return Results.LocalRedirect(SignInCookie.GetLocalReturnUrl(grant.Data.TryGetValue(ReturnUrlKey, out var returnUrl) ? returnUrl : null));

        IResult Failed(string reason = "failed")
        {
            return Results.LocalRedirect($"{AuthorizationServerDefaults.SignInPath}?error={reason}");
        }
    }

    private static async Task<IResult> External(IOptions<AuthorizationServerOptions> authorizationServerOptions, IOAuthService oauthService, IOptions<OAuthOptions> oauthOptions, string provider, string? returnUrl, CancellationToken cancellationToken)
    {
        if (!SignInProviders.Get(oauthOptions.Value).Any(item => item.Name.Equals(provider, StringComparison.OrdinalIgnoreCase)))
        {
            return Results.NotFound();
        }

        var issuer = Guard.AgainstEmpty(authorizationServerOptions.Value.Issuer).TrimEnd('/');

        var authorizationUrl = await oauthService.AuthenticateAsync(provider, $"{issuer}{AuthorizationServerDefaults.SignInPath}/callback", new Dictionary<string, string>
        {
            { "Application", "Access" },
            { ReturnUrlKey, SignInCookie.GetLocalReturnUrl(returnUrl) }
        }, cancellationToken);

        return Results.Redirect(authorizationUrl);
    }

    public static WebApplication MapSignInEndpoints(this WebApplication app)
    {
        app.MapGet($"{AuthorizationServerDefaults.SignInPath}/external/{{provider}}", External)
            .RequireRateLimiting(RateLimiting.SignInPolicyName)
            .ExcludeFromDescription();

        app.MapGet($"{AuthorizationServerDefaults.SignInPath}/callback", Callback)
            .RequireRateLimiting(RateLimiting.SignInPolicyName)
            .ExcludeFromDescription();

        app.MapGet($"{AuthorizationServerDefaults.SignInPath}/site.css", () => Results.Text(Stylesheet, "text/css"))
            .ExcludeFromDescription();

        return app;
    }
}

public record SignInProvider(string Name, string DisplayName);

public static class SignInProviders
{
    /// <summary>
    ///     The upstream providers offered on the sign-in page: those not restricted to specific applications, or
    ///     available to `Access`.
    /// </summary>
    public static IEnumerable<SignInProvider> Get(OAuthOptions oauthOptions)
    {
        return Guard.AgainstNull(oauthOptions).Providers
            .Where(pair => pair.Value.Applications.Count == 0 || pair.Value.Applications.Any(application => application.Equals("Access", StringComparison.OrdinalIgnoreCase)))
            .Select(pair => new SignInProvider(pair.Key, string.IsNullOrWhiteSpace(pair.Value.DisplayName) ? pair.Key : pair.Value.DisplayName));
    }
}
