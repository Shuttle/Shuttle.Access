using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using Shuttle.Access.Application;
using Shuttle.Mediator;
using Shuttle.OAuth;

namespace Shuttle.Access.WebApi.Pages;

/// <summary>
///     The interactive sign-in: the identity name and password and, for an identity with an authenticator, the
///     authenticator code (or a recovery code) on the same page once the password has been verified.
/// </summary>
public class SignInModel(IOptions<ApiOptions> apiOptions, IOptions<OAuthOptions> oauthOptions, IMediator mediator, IPendingSignInService pendingSignInService, IAuthenticationService authenticationService) : PageModel
{
    public const string CodeHandler = "Code";

    public bool AllowPasswordAuthentication => apiOptions.Value.AllowPasswordAuthentication;

    [BindProperty]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    ///     Set once the password has been verified for an identity with an authenticator: only the code is asked for.
    /// </summary>
    public bool CodeRequired { get; private set; }

    public string? ErrorMessage { get; private set; }

    [BindProperty]
    public string IdentityName { get; set; } = string.Empty;

    [BindProperty]
    public string Password { get; set; } = string.Empty;

    public List<SignInProvider> Providers { get; private set; } = [];

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    /// <summary>
    ///     Set when the client asked for the identity to be selected (`prompt=select_account`) while signed in: the
    ///     identity may continue as this one or sign in with a different identity.
    /// </summary>
    public string? SelectAccountAs { get; private set; }

    public string? SignedInAs { get; private set; }

    public string GetContinueUrl()
    {
        return SignInCookie.GetLocalReturnUrl(ReturnUrl);
    }

    public string GetExternalUrl(SignInProvider provider)
    {
        return $"{AuthorizationServerDefaults.SignInPath}/external/{Uri.EscapeDataString(provider.Name)}?returnUrl={Uri.EscapeDataString(SignInCookie.GetLocalReturnUrl(ReturnUrl))}";
    }

    public string? GetSvg(SignInProvider provider)
    {
        return SignInProviders.GetSvg(apiOptions.Value.ExtensionFolder, provider);
    }

    public string GetRestartUrl()
    {
        return $"{AuthorizationServerDefaults.SignInPath}?restart=true&returnUrl={Uri.EscapeDataString(SignInCookie.GetLocalReturnUrl(ReturnUrl))}";
    }

    public async Task OnGetAsync(string? error, bool restart, bool selectAccount)
    {
        Providers = SignInProviders.Get(oauthOptions.Value).ToList();

        if (selectAccount && !string.IsNullOrWhiteSpace(ReturnUrl))
        {
            pendingSignInService.Clear(HttpContext);

            var signedIn = await HttpContext.AuthenticateAsync(AuthorizationServerDefaults.SignInScheme);

            if (signedIn.Succeeded && !string.IsNullOrWhiteSpace(signedIn.Principal.Identity?.Name))
            {
                SelectAccountAs = signedIn.Principal.Identity.Name;

                return;
            }
        }

        ErrorMessage = error switch
        {
            null or "" => null,
            "registered" => "Your identity has been registered; please sign in again shortly.",
            _ => "The sign-in failed."
        };

        if (restart)
        {
            pendingSignInService.Clear(HttpContext);
        }
        else if (AllowPasswordAuthentication && pendingSignInService.Find(HttpContext) is { } pending)
        {
            // the password has already been verified (e.g. the page was reloaded)
            AskForCode(pending.IdentityName);

            return;
        }

        if (string.IsNullOrWhiteSpace(ReturnUrl))
        {
            var result = await HttpContext.AuthenticateAsync(AuthorizationServerDefaults.SignInScheme);

            SignedInAs = result.Succeeded ? result.Principal.Identity?.Name : null;
        }
    }

    public async Task<IActionResult> OnPostAsync()
    {
        Providers = SignInProviders.Get(oauthOptions.Value).ToList();

        if (!AllowPasswordAuthentication)
        {
            return BadRequest();
        }

        if (string.IsNullOrWhiteSpace(IdentityName) || string.IsNullOrWhiteSpace(Password))
        {
            ErrorMessage = "Enter your identity name and password.";

            return Page();
        }

        // the password check includes the lockout after repeated failures
        var sessionRequest = new SessionRequest(IdentityName.Trim())
            .WithApplication(AuthorizationServerDefaults.SignInApplication)
            .UsePassword(Password);

        await mediator.SendAsync(sessionRequest, HttpContext.RequestAborted);

        if (sessionRequest.Result == SessionRequestResult.SecondFactorRequired)
        {
            // only for an identity that has registered an authenticator
            pendingSignInService.Start(HttpContext, sessionRequest.IdentityName);

            AskForCode(sessionRequest.IdentityName);

            return Page();
        }

        // a new password sign-in replaces any pending one
        pendingSignInService.Clear(HttpContext);

        if (!sessionRequest.HasSession)
        {
            // the same message whether the identity is unknown, locked, not activated or the password is wrong
            ErrorMessage = "The identity name or password is incorrect.";
            Password = string.Empty;

            return Page();
        }

        await SignInCookie.SignInAsync(HttpContext, sessionRequest.Session, SignInCookie.GetPasswordMethods(sessionRequest.SecondFactor));

        return LocalRedirect(SignInCookie.GetLocalReturnUrl(ReturnUrl));
    }

    public async Task<IActionResult> OnPostCodeAsync()
    {
        Providers = SignInProviders.Get(oauthOptions.Value).ToList();

        if (!AllowPasswordAuthentication)
        {
            return BadRequest();
        }

        var pending = pendingSignInService.Find(HttpContext);

        if (pending == null)
        {
            return Restart();
        }

        var code = Code.Trim();

        AskForCode(pending.IdentityName);

        if (string.IsNullOrWhiteSpace(code))
        {
            ErrorMessage = "Enter the code from your authenticator app.";

            return Page();
        }

        // counts towards the same lockout as the password
        var result = await authenticationService.VerifySecondFactorAsync(pending.IdentityName, code, HttpContext.RequestAborted);

        if (!result.Authenticated)
        {
            ErrorMessage = "The code is incorrect or has already been used.";

            return Page();
        }

        var sessionRequest = new SessionRequest(pending.IdentityName)
            .WithApplication(AuthorizationServerDefaults.SignInApplication)
            .UseDirect();

        await mediator.SendAsync(sessionRequest, HttpContext.RequestAborted);

        pendingSignInService.Clear(HttpContext);

        if (!sessionRequest.HasSession)
        {
            return Restart();
        }

        await SignInCookie.SignInAsync(HttpContext, sessionRequest.Session, SignInCookie.GetPasswordMethods(result.SecondFactor));

        return LocalRedirect(SignInCookie.GetLocalReturnUrl(ReturnUrl));
    }

    private void AskForCode(string identityName)
    {
        CodeRequired = true;
        IdentityName = identityName;
        Password = string.Empty;
        Code = string.Empty;

        ModelState.Clear();
    }

    private IActionResult Restart()
    {
        pendingSignInService.Clear(HttpContext);

        return LocalRedirect($"{AuthorizationServerDefaults.SignInPath}?returnUrl={Uri.EscapeDataString(SignInCookie.GetLocalReturnUrl(ReturnUrl))}");
    }
}
