using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using OpenIddict.Abstractions;

namespace Shuttle.Access.WebApi.Pages;

/// <summary>
///     Asks for consent on behalf of a client registered with explicit consent.  The answer is posted, with the
///     original authorization request, back to the authorization endpoint, which records it.
/// </summary>
public class ConsentModel(IOpenIddictApplicationManager applicationManager) : PageModel
{
    public string Action { get; private set; } = string.Empty;
    public string ClientName { get; private set; } = string.Empty;
    public string IdentityName { get; private set; } = string.Empty;
    public List<KeyValuePair<string, string>> Parameters { get; } = [];
    public List<string> Scopes { get; } = [];

    public async Task<IActionResult> OnGetAsync(string? returnUrl)
    {
        var result = await HttpContext.AuthenticateAsync(AuthorizationServerDefaults.SignInScheme);

        if (!result.Succeeded ||
            string.IsNullOrWhiteSpace(returnUrl) ||
            !returnUrl.StartsWith($"{ConnectEndpoints.AuthorizePath}?", StringComparison.Ordinal))
        {
            return BadRequest();
        }

        IdentityName = result.Principal.Identity?.Name ?? string.Empty;
        Action = ConnectEndpoints.AuthorizePath;

        foreach (var (key, values) in QueryHelpers.ParseQuery(new Uri(new Uri("http://localhost"), returnUrl).Query))
        {
            foreach (var value in values)
            {
                Parameters.Add(new(key, value ?? string.Empty));

                if (key == OpenIddictConstants.Parameters.Scope && !string.IsNullOrWhiteSpace(value))
                {
                    Scopes.AddRange(value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
                }
            }
        }

        var clientId = Parameters.FirstOrDefault(item => item.Key == OpenIddictConstants.Parameters.ClientId).Value;
        var application = string.IsNullOrWhiteSpace(clientId) ? null : await applicationManager.FindByClientIdAsync(clientId, HttpContext.RequestAborted);

        if (application == null)
        {
            return BadRequest();
        }

        ClientName = await applicationManager.GetDisplayNameAsync(application, HttpContext.RequestAborted) ?? clientId!;

        return Page();
    }
}
