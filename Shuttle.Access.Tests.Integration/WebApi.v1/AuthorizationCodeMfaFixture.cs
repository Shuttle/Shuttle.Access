using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Moq;
using NUnit.Framework;
using Shuttle.Access.WebApi;
using Shuttle.Access.WebApi.Pages;

namespace Shuttle.Access.Tests.Integration.WebApi.v1;

/// <summary>
///     The second step of the interactive password sign-in for an identity with an authenticator.
/// </summary>
public partial class AuthorizationCodeFixture
{
    private const string AuthenticatorCode = "123456";

    private static JsonElement GetPayload(string jwt)
    {
        var payload = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');

        return JsonDocument.Parse(Convert.FromBase64String(payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '='))).RootElement;
    }

    [Test]
    public async Task Should_require_the_authenticator_code_after_the_password_async()
    {
        var sessions = new Sessions();
        var authenticationService = new Mock<IAuthenticationService>();

        authenticationService.Setup(m => m.VerifySecondFactorAsync(IdentityName, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, string code, CancellationToken _) => code == AuthenticatorCode ? AuthenticationResult.SuccessWithAuthenticator : AuthenticationResult.Failure);

        await using var factory = GetFactory(sessions, new(), authenticationService: authenticationService.Object);

        var client = GetClient(factory);
        var codeVerifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var codeChallenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));

        // the password alone signs nothing in: the sign-in redirects to the second-factor page
        var mfaPage = await SignInAsync(client, codeChallenge, MfaPassword);

        Assert.That(mfaPage.StatusCode, Is.EqualTo(HttpStatusCode.OK), await mfaPage.Content.ReadAsStringAsync());
        Assert.That(mfaPage.RequestMessage!.RequestUri!.AbsolutePath, Is.EqualTo(SignInMfaModel.Path));
        Assert.That(sessions.Current, Is.Null);

        async Task<HttpResponseMessage> PostCodeAsync(string code)
        {
            var html = await mfaPage.Content.ReadAsStringAsync();

            return await client.PostAsync(mfaPage.RequestMessage!.RequestUri, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = GetRequestVerificationToken(html),
                ["ReturnUrl"] = QueryHelpers.ParseQuery(mfaPage.RequestMessage.RequestUri!.Query)["returnUrl"].ToString(),
                ["Code"] = code
            }));
        }

        var wrong = await PostCodeAsync("654321");

        Assert.That(wrong.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await wrong.Content.ReadAsStringAsync(), Does.Contain("incorrect"));
        Assert.That(sessions.Current, Is.Null);

        var verified = await PostCodeAsync(AuthenticatorCode);

        // back to the authorization endpoint, now signed in
        var tokens = await RedeemAsync(client, await FollowAsync(client, verified), codeVerifier);

        var amr = GetPayload(tokens.GetProperty("id_token").GetString()!).GetProperty("amr").EnumerateArray().Select(item => item.GetString()).ToList();

        Assert.That(amr, Is.EquivalentTo(new[] { SignInCookie.PasswordMethod, SignInCookie.OneTimePasswordMethod, SignInCookie.MultiFactorMethod }));
    }

    [Test]
    public async Task Should_not_show_the_second_factor_page_without_a_verified_password_async()
    {
        await using var factory = GetFactory(new(), new());

        var response = await GetClient(factory).GetAsync(SignInMfaModel.Path);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.OriginalString, Does.StartWith($"{AuthorizationServerDefaults.SignInPath}?"));
    }
}
