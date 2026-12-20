using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Shuttle.Access.WebApi.Pages;

/// <summary>
///     Confirms a sign-out that did not come with an `id_token_hint` (so it may not have been asked for by the
///     identity itself), and reports a completed sign-out.  The confirmation is posted, with the original end-session
///     request, back to the end-session endpoint.
/// </summary>
public class SignOutModel : PageModel
{
    public string? IdentityName { get; private set; }
    public List<KeyValuePair<string, string>> Parameters { get; } = [];
    public bool SignedOut { get; private set; }

    public async Task OnGetAsync(bool done = false)
    {
        SignedOut = done;

        if (done)
        {
            return;
        }

        var result = await HttpContext.AuthenticateAsync(AuthorizationServerDefaults.SignInScheme);

        IdentityName = result.Succeeded ? result.Principal.Identity?.Name : null;

        foreach (var (key, values) in Request.Query.Where(item => item.Key != "done"))
        {
            foreach (var value in values)
            {
                Parameters.Add(new(key, value ?? string.Empty));
            }
        }
    }
}
