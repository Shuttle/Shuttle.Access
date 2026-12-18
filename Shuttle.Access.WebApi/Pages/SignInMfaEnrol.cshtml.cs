using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using Shuttle.Access.Application;
using Shuttle.Mediator;

namespace Shuttle.Access.WebApi.Pages;

/// <summary>
///     Registers an authenticator during a password sign-in, when a second factor is required
///     (`Shuttle:Access:Mfa:Required`) and the identity has none yet.
/// </summary>
public class SignInMfaEnrolModel(IOptions<AccessOptions> accessOptions, IPendingSignInService pendingSignInService, IAuthenticatorEnrolmentService authenticatorEnrolmentService, IAuthenticatorSecretProtector authenticatorSecretProtector, IHashingService hashingService, IIdentityQuery identityQuery, IMediator mediator) : PageModel
{
    public const string Path = $"{AuthorizationServerDefaults.SignInPath}/mfa/enrol";

    [BindProperty]
    [Required]
    public string Code { get; set; } = string.Empty;

    public string? ErrorMessage { get; private set; }

    public List<string> RecoveryCodes { get; private set; } = [];

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public Contracts.v1.AuthenticatorSetup? Setup { get; private set; }

    [BindProperty]
    public string SetupToken { get; set; } = string.Empty;

    public string GetContinueUrl()
    {
        return SignInCookie.GetLocalReturnUrl(ReturnUrl);
    }

    public IActionResult OnGet()
    {
        var pending = pendingSignInService.Find(HttpContext);

        if (pending is not { EnrolmentRequired: true })
        {
            return Restart();
        }

        Begin(authenticatorEnrolmentService.Begin(pending.IdentityName));

        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var pending = pendingSignInService.Find(HttpContext);

        if (pending is not { EnrolmentRequired: true })
        {
            return Restart();
        }

        var identityId = await identityQuery.IdAsync(pending.IdentityName, HttpContext.RequestAborted);

        var (result, recoveryCodes) = await AuthenticatorEndpoints.RegisterAsync(SetupToken, Code, identityId, pending.IdentityName, accessOptions.Value.SystemTenantId, authenticatorEnrolmentService, authenticatorSecretProtector, hashingService, accessOptions.Value, mediator);

        switch (result)
        {
            case AuthenticatorRegistrationResult.InvalidCode:
            {
                ErrorMessage = "The code is incorrect; check the time on your device and try again.";

                Begin(authenticatorEnrolmentService.Resume(SetupToken, pending.IdentityName) ?? authenticatorEnrolmentService.Begin(pending.IdentityName));

                return Page();
            }
            case AuthenticatorRegistrationResult.AlreadyRegistered:
            {
                // registered meanwhile (e.g. in another tab): verify with it instead
                pendingSignInService.Start(HttpContext, pending.IdentityName, false);

                return LocalRedirect($"{SignInMfaModel.Path}?returnUrl={Uri.EscapeDataString(GetContinueUrl())}");
            }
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

        await SignInCookie.SignInAsync(HttpContext, sessionRequest.Session, SignInCookie.GetPasswordMethods(SecondFactorType.Authenticator));

        RecoveryCodes = recoveryCodes;

        return Page();
    }

    private void Begin(Contracts.v1.AuthenticatorSetup setup)
    {
        Setup = setup;
        SetupToken = setup.SetupToken;
        Code = string.Empty;

        ModelState.Clear();
    }

    private IActionResult Restart()
    {
        pendingSignInService.Clear(HttpContext);

        return LocalRedirect($"{AuthorizationServerDefaults.SignInPath}?returnUrl={Uri.EscapeDataString(SignInCookie.GetLocalReturnUrl(ReturnUrl))}");
    }
}
