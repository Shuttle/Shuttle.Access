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
    private static readonly Lazy<string> Stylesheet = new(() =>
    {
        using var stream = typeof(SignInEndpoints).Assembly.GetManifestResourceStream(StylesheetResourceName) ?? throw new InvalidOperationException($"The embedded resource '{StylesheetResourceName}' could not be found.");
        using var reader = new StreamReader(stream);

        return reader.ReadToEnd();
    });

    private const string StylesheetResourceName = "Shuttle.Access.WebApi.SignIn.css";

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

        app.MapGet($"{AuthorizationServerDefaults.SignInPath}/site.css", () => Results.Text(Stylesheet.Value, "text/css"))
            .ExcludeFromDescription();

        return app;
    }
}

/// <summary>
///     An upstream provider offered on the sign-in page; `SvgFileName` names its logo in the `OAuth` folder of the
///     extension folder, as for the providers listed to the Portal.
/// </summary>
public record SignInProvider(string Name, string DisplayName, string SvgFileName);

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
            .Select(pair => new SignInProvider(pair.Key, string.IsNullOrWhiteSpace(pair.Value.DisplayName) ? pair.Key : pair.Value.DisplayName, string.IsNullOrWhiteSpace(pair.Value.SvgFileName) ? pair.Key : pair.Value.SvgFileName));
    }

    /// <summary>
    ///     The logo of the provider (`{extensionFolder}/OAuth/{SvgFileName}.svg`), or null when there is none.
    /// </summary>
    public static string? GetSvg(string extensionFolder, SignInProvider provider)
    {
        Guard.AgainstNull(provider);

        if (string.IsNullOrWhiteSpace(extensionFolder))
        {
            return null;
        }

        var path = Path.ChangeExtension(Path.Combine(extensionFolder, "OAuth", provider.SvgFileName), ".svg");

        return File.Exists(path) ? File.ReadAllText(path) : null;
    }
}
