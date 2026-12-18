using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Shuttle.Access.Application;
using Shuttle.Mediator;

namespace Shuttle.Access.WebApi.Pages;

/// <summary>
///     The second step of a password sign-in: the authenticator code, or a recovery code.
/// </summary>
public class SignInMfaModel(IPendingSignInService pendingSignInService, IAuthenticationService authenticationService, IMediator mediator) : PageModel
{
    public const string Path = $"{AuthorizationServerDefaults.SignInPath}/mfa";

    [BindProperty]
    [Required]
    public string Code { get; set; } = string.Empty;

    public string? ErrorMessage { get; private set; }

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public IActionResult OnGet()
    {
        return pendingSignInService.Find(HttpContext) is { EnrolmentRequired: false } ? Page() : Restart();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var pending = pendingSignInService.Find(HttpContext);

        if (pending is not { EnrolmentRequired: false })
        {
            return Restart();
        }

        if (!ModelState.IsValid)
        {
            ErrorMessage = "Enter the code from your authenticator app.";

            return Page();
        }

        // counts towards the same lockout as the password
        var result = await authenticationService.VerifySecondFactorAsync(pending.IdentityName, Code, HttpContext.RequestAborted);

        Code = string.Empty;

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

    private IActionResult Restart()
    {
        pendingSignInService.Clear(HttpContext);

        return LocalRedirect($"{AuthorizationServerDefaults.SignInPath}?returnUrl={Uri.EscapeDataString(SignInCookie.GetLocalReturnUrl(ReturnUrl))}");
    }
}
