using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using Shuttle.Access.Application;
using Shuttle.Mediator;
using Shuttle.OAuth;

namespace Shuttle.Access.WebApi.Pages;

public class SignInModel(IOptions<ApiOptions> apiOptions, IOptions<OAuthOptions> oauthOptions, IMediator mediator, IPendingSignInService pendingSignInService) : PageModel
{
    public bool AllowPasswordAuthentication => apiOptions.Value.AllowPasswordAuthentication;

    public string? ErrorMessage { get; private set; }

    [BindProperty]
    [Required]
    public string IdentityName { get; set; } = string.Empty;

    [BindProperty]
    [Required]
    public string Password { get; set; } = string.Empty;

    public List<SignInProvider> Providers { get; private set; } = [];

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public string? SignedInAs { get; private set; }

    public string GetExternalUrl(SignInProvider provider)
    {
        return $"{AuthorizationServerDefaults.SignInPath}/external/{Uri.EscapeDataString(provider.Name)}?returnUrl={Uri.EscapeDataString(SignInCookie.GetLocalReturnUrl(ReturnUrl))}";
    }

    public async Task OnGetAsync(string? error)
    {
        Providers = SignInProviders.Get(oauthOptions.Value).ToList();

        ErrorMessage = error switch
        {
            null or "" => null,
            "registered" => "Your identity has been registered; please sign in again shortly.",
            _ => "The sign-in failed."
        };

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

        if (!ModelState.IsValid)
        {
            ErrorMessage = "Enter your identity name and password.";
            return Page();
        }

        // the password check includes the lockout after repeated failures
        var sessionRequest = new SessionRequest(IdentityName.Trim())
            .WithApplication(AuthorizationServerDefaults.SignInApplication)
            .UsePassword(Password);

        await mediator.SendAsync(sessionRequest, HttpContext.RequestAborted);

        if (sessionRequest.Result is SessionRequestResult.SecondFactorRequired or SessionRequestResult.SecondFactorEnrolmentRequired)
        {
            var enrolmentRequired = sessionRequest.Result == SessionRequestResult.SecondFactorEnrolmentRequired;

            pendingSignInService.Start(HttpContext, sessionRequest.IdentityName, enrolmentRequired);

            return LocalRedirect($"{(enrolmentRequired ? SignInMfaEnrolModel.Path : SignInMfaModel.Path)}?returnUrl={Uri.EscapeDataString(SignInCookie.GetLocalReturnUrl(ReturnUrl))}");
        }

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
}
