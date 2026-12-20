using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using NUnit.Framework;
using Shuttle.Access.Application;
using Shuttle.Access.SqlServer;
using Shuttle.Access.WebApi;
using Shuttle.Mediator;

namespace Shuttle.Access.Tests.Integration.WebApi.v1;

/// <summary>
///     The interactive flow of the authorization server: sign-in on the issuer's origin, the authorization code grant
///     with PKCE, refresh, userinfo and end-session, and that deleting the session ends every token issued for it.
/// </summary>
public partial class AuthorizationCodeFixture
{
    private const string ClientId = "portal";
    private const string IdentityName = "user@example.com";
    private const string MfaPassword = "correct-password-with-authenticator";
    private const string Password = "correct-password";
    private const string PostLogoutRedirectUri = "http://localhost:3005/";
    private const string RedirectUri = "http://localhost:3005/signin-callback";

    private static readonly Guid IdentityId = Guid.NewGuid();

    private class Sessions
    {
        public Query.Session? Current { get; set; }
    }

    private static string Base64Url(byte[] value)
    {
        return Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static async Task<HttpResponseMessage> FollowAsync(HttpClient client, HttpResponseMessage response)
    {
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await response.Content.ReadAsStringAsync());

        return await client.GetAsync(response.Headers.Location);
    }

    private static string GetAuthorizeUrl(string? codeChallenge, string? prompt = null)
    {
        var parameters = new Dictionary<string, string?>
        {
            ["client_id"] = ClientId,
            ["response_type"] = "code",
            ["redirect_uri"] = RedirectUri,
            ["scope"] = "openid profile offline_access access",
            ["state"] = "state-value"
        };

        if (codeChallenge != null)
        {
            parameters["code_challenge"] = codeChallenge;
            parameters["code_challenge_method"] = "S256";
        }

        if (prompt != null)
        {
            parameters["prompt"] = prompt;
        }

        return QueryHelpers.AddQueryString(ConnectEndpoints.AuthorizePath, parameters);
    }

    private static HttpClient GetClient(FixtureWebApplicationFactory factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });

        client.DefaultRequestHeaders.Authorization = null;

        return client;
    }

    private static FixtureWebApplicationFactory GetFactory(Sessions sessions, Mock<IAuthorizationRevocationService> authorizationRevocationService, ClientConsentType consentType = ClientConsentType.Implicit, ClientType clientType = ClientType.Public, bool requirePkceForConfidentialClients = true, IAuthenticationService? authenticationService = null)
    {
        var databaseName = Guid.NewGuid().ToString("N");

        var factory = new FixtureWebApplicationFactory(builder =>
        {
            builder.UseSetting("Shuttle:Access:AuthorizationServer:Enabled", "true");
            builder.UseSetting("Shuttle:Access:AuthorizationServer:Issuer", "http://localhost/");
            builder.UseSetting("Shuttle:Access:AuthorizationServer:PruneInterval", "00:00:00");
            builder.UseSetting("Shuttle:Access:AuthorizationServer:Development:Enabled", "true");
            builder.UseSetting("Shuttle:Access:AuthorizationServer:Development:AllowHttp", "true");
            builder.UseSetting("Shuttle:Access:AuthorizationServer:Development:UseDevelopmentCertificates", "false");
            builder.UseSetting("Shuttle:Access:AuthorizationServer:Development:UseEphemeralKeys", "true");
            builder.UseSetting("Shuttle:Access:Api:AllowPasswordAuthentication", "true");
            builder.UseSetting("Shuttle:Access:AuthorizationServer:RequirePkceForConfidentialClients", requirePkceForConfidentialClients.ToString());
        }, useAccessSessionResolver: true, configureServices: services =>
        {
            services.RemoveAll<DbContextOptions<AccessDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AccessDbContext>>();

            services.AddDbContext<AccessDbContext>(options => options
                .UseInMemoryDatabase(databaseName)
                .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning)));

            // OpenIddict revokes in bulk (`ExecuteUpdate`), which the in-memory provider does not support
            services.Replace(ServiceDescriptor.Singleton(authorizationRevocationService.Object));

            if (authenticationService != null)
            {
                services.Replace(ServiceDescriptor.Scoped(_ => authenticationService));
            }
        });

        factory.IdentityQuery.Setup(m => m.SearchAsync(It.IsAny<Query.Identity.Specification>(), It.IsAny<CancellationToken>())).ReturnsAsync([
            new Query.Identity { Id = IdentityId, Name = IdentityName, DateActivated = DateTimeOffset.UtcNow, Tenants = [new() { Id = new AccessOptions().SystemTenantId, Name = "System", Status = TenantStatus.Active }] }
        ]);

        factory.Mediator.Setup(m => m.SendAsync<MediatorMiddleware>(It.IsAny<SessionRequest>(), It.IsAny<CancellationToken>()))
            .Callback<object, CancellationToken>((message, _) =>
            {
                var request = (SessionRequest)message;

                if (request.RequestType == SessionRequestType.Password && request.GetPassword() == MfaPassword)
                {
                    request.SecondFactorRequired();
                    return;
                }

                if (request.RequestType == SessionRequestType.Password && request.GetPassword() != Password)
                {
                    request.Forbidden();
                    return;
                }

                sessions.Current ??= new()
                {
                    Id = Guid.NewGuid(),
                    IdentityId = IdentityId,
                    IdentityName = IdentityName,
                    Permissions = [new() { Id = Guid.NewGuid(), Name = "access://sessions/view", TenantId = new AccessOptions().SystemTenantId }],
                    DateRegistered = DateTimeOffset.UtcNow,
                    ExpiryDate = DateTimeOffset.UtcNow.AddHours(8)
                };

                request.Registered(Guid.NewGuid(), sessions.Current);
            })
            .ReturnsAsync(true);

        factory.SessionQuery.Setup(m => m.SearchAsync(It.IsAny<Query.Session.Specification>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Query.Session.Specification specification, CancellationToken _) =>
                sessions.Current != null && (!specification.HasIds || specification.Ids.Contains(sessions.Current.Id)) ? [sessions.Current] : []);

        factory.SessionQuery.Setup(m => m.RemoveAsync(It.IsAny<Query.Session.Specification>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Query.Session.Specification specification, CancellationToken _) =>
            {
                if (sessions.Current == null || (specification.HasIds && !specification.Ids.Contains(sessions.Current.Id)))
                {
                    return 0;
                }

                sessions.Current = null;

                return 1;
            });

        using var scope = factory.Services.CreateScope();

        var accessDbContext = scope.ServiceProvider.GetRequiredService<AccessDbContext>();

        var client = new SqlServer.Models.Client
        {
            Id = Guid.NewGuid(),
            ClientId = ClientId,
            DisplayName = "Portal",
            ClientType = (int)clientType,
            ApplicationType = (int)ClientApplicationType.Web,
            ConsentType = (int)consentType,
            SecretHash = clientType == ClientType.Confidential ? scope.ServiceProvider.GetRequiredService<IHashingService>().HashPassword("portal-secret") : null,
            GrantTypes = [ClientGrantTypes.AuthorizationCode, ClientGrantTypes.RefreshToken],
            Scopes = ["openid", "profile", "offline_access", AccessScopes.Access],
            RedirectUris = [RedirectUri],
            PostLogoutRedirectUris = [PostLogoutRedirectUri],
            Status = (int)ClientStatus.Active
        };

        var application = new OpenIddict.EntityFrameworkCore.Models.OpenIddictEntityFrameworkCoreApplication<Guid>();

        client.ApplyTo(application);

        accessDbContext.ClientApplications.Add(application);
        accessDbContext.SaveChanges();

        return factory;
    }

    private static string GetRequestVerificationToken(string html)
    {
        var match = RequestVerificationTokenRegex().Match(html);

        Assert.That(match.Success, Is.True, html);

        return WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    /// <summary>
    ///     Signs in through the sign-in page and returns the redirect to the client's redirect URI.
    /// </summary>
    private static async Task<HttpResponseMessage> SignInAsync(HttpClient client, string codeChallenge, string password = Password)
    {
        var signInPage = await FollowAsync(client, await client.GetAsync(GetAuthorizeUrl(codeChallenge)));

        Assert.That(signInPage.RequestMessage!.RequestUri!.AbsolutePath, Is.EqualTo(AuthorizationServerDefaults.SignInPath));
        Assert.That(signInPage.Headers.TryGetValues("Content-Security-Policy", out _), Is.True);

        var html = await signInPage.Content.ReadAsStringAsync();

        var signIn = await client.PostAsync(signInPage.RequestMessage.RequestUri, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = GetRequestVerificationToken(html),
            ["ReturnUrl"] = QueryHelpers.ParseQuery(signInPage.RequestMessage.RequestUri.Query)["returnUrl"].ToString(),
            ["IdentityName"] = IdentityName,
            ["Password"] = password
        }));

        if (signIn.StatusCode != HttpStatusCode.Redirect)
        {
            return signIn;
        }

        // back to the authorization endpoint, now signed in
        return await FollowAsync(client, signIn);
    }

    private static async Task<JsonElement> RedeemAsync(HttpClient client, HttpResponseMessage authorization, string codeVerifier)
    {
        Assert.That(authorization.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await authorization.Content.ReadAsStringAsync());

        var location = authorization.Headers.Location!;

        Assert.That(location.GetLeftPart(UriPartial.Path), Is.EqualTo(RedirectUri));

        var query = QueryHelpers.ParseQuery(location.Query);

        Assert.That(query["state"].ToString(), Is.EqualTo("state-value"));
        Assert.That(query.ContainsKey("code"), Is.True, location.ToString());

        return await TokenAsync(client, new()
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = ClientId,
            ["code"] = query["code"].ToString(),
            ["redirect_uri"] = RedirectUri,
            ["code_verifier"] = codeVerifier
        });
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex RequestVerificationTokenRegex();

    [Test]
    public async Task Should_sign_in_with_the_authorization_code_flow_and_end_the_session_everywhere_async()
    {
        var sessions = new Sessions();
        var authorizationRevocationService = new Mock<IAuthorizationRevocationService>();

        await using var factory = GetFactory(sessions, authorizationRevocationService);

        var client = GetClient(factory);
        var codeVerifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var codeChallenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));

        var tokens = await RedeemAsync(client, await SignInAsync(client, codeChallenge), codeVerifier);

        var accessToken = tokens.GetProperty("access_token").GetString()!;
        var refreshToken = tokens.GetProperty("refresh_token").GetString()!;

        Assert.That(tokens.TryGetProperty("id_token", out _), Is.True);

        // the access token is accepted by Shuttle.Access (and so by every application secured with it)
        using (var self = new HttpRequestMessage(HttpMethod.Get, "/v1/sessions/self"))
        {
            self.Headers.Authorization = new("Bearer", accessToken);

            var response = await client.SendAsync(self);

            Assert.That(response.IsSuccessStatusCode, Is.True, await response.Content.ReadAsStringAsync());
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain(IdentityName));
        }

        using (var tenants = new HttpRequestMessage(HttpMethod.Get, "/v1/sessions/self/tenants"))
        {
            tenants.Headers.Authorization = new("Bearer", accessToken);

            var response = await client.SendAsync(tenants);

            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("System"));
        }

        using (var userInfo = new HttpRequestMessage(HttpMethod.Get, ConnectEndpoints.UserInfoPath))
        {
            userInfo.Headers.Authorization = new("Bearer", accessToken);

            var response = await client.SendAsync(userInfo);

            Assert.That(response.IsSuccessStatusCode, Is.True, await response.Content.ReadAsStringAsync());
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain($"\"preferred_username\":\"{IdentityName}\""));
        }

        var refreshed = await TokenAsync(client, new()
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = ClientId,
            ["refresh_token"] = refreshToken
        });

        Assert.That(refreshed.GetProperty("access_token").GetString(), Is.Not.Empty);

        // an already signed-in identity is not asked to sign in again
        var silent = await client.GetAsync(GetAuthorizeUrl(codeChallenge, "none"));

        Assert.That(silent.Headers.Location?.Query, Does.Contain("code="));

        // "log out everywhere"
        using (var delete = new HttpRequestMessage(HttpMethod.Delete, "/v1/sessions/self"))
        {
            delete.Headers.Authorization = new("Bearer", accessToken);

            Assert.That((await client.SendAsync(delete)).IsSuccessStatusCode, Is.True);
        }

        Assert.That(sessions.Current, Is.Null);

        authorizationRevocationService.Verify(m => m.RevokeAsync(IdentityId, It.IsAny<CancellationToken>()), Times.Once);

        using (var self = new HttpRequestMessage(HttpMethod.Get, "/v1/sessions/self"))
        {
            self.Headers.Authorization = new("Bearer", accessToken);

            Assert.That((await client.SendAsync(self)).IsSuccessStatusCode, Is.False);
        }

        using (var refresh = new HttpRequestMessage(HttpMethod.Post, ConnectEndpoints.TokenPath))
        {
            refresh.Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["client_id"] = ClientId,
                ["refresh_token"] = refreshed.GetProperty("refresh_token").GetString()!
            });

            var response = await client.SendAsync(refresh);

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
            Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("invalid_grant"));
        }

        // the sign-in cookie belonged to the deleted session, so a new sign-in is required
        var authorize = await client.GetAsync(GetAuthorizeUrl(codeChallenge));

        Assert.That(authorize.Headers.Location?.OriginalString, Does.StartWith(AuthorizationServerDefaults.SignInPath));
    }

    [Test]
    public async Task Should_end_the_session_async()
    {
        var sessions = new Sessions();
        var authorizationRevocationService = new Mock<IAuthorizationRevocationService>();

        await using var factory = GetFactory(sessions, authorizationRevocationService);

        var client = GetClient(factory);
        var codeVerifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var codeChallenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));

        var tokens = await RedeemAsync(client, await SignInAsync(client, codeChallenge), codeVerifier);

        // without an `id_token_hint` the sign-out is confirmed first
        var confirmation = await client.GetAsync($"{ConnectEndpoints.EndSessionPath}?post_logout_redirect_uri={Uri.EscapeDataString(PostLogoutRedirectUri)}&client_id={ClientId}");

        Assert.That(confirmation.Headers.Location?.OriginalString, Does.StartWith(AuthorizationServerDefaults.SignOutPath));
        Assert.That(sessions.Current, Is.Not.Null);

        var endSession = await client.GetAsync($"{ConnectEndpoints.EndSessionPath}?id_token_hint={tokens.GetProperty("id_token").GetString()}&post_logout_redirect_uri={Uri.EscapeDataString(PostLogoutRedirectUri)}");

        Assert.That(endSession.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await endSession.Content.ReadAsStringAsync());
        Assert.That(endSession.Headers.Location?.ToString(), Is.EqualTo(PostLogoutRedirectUri));
        Assert.That(sessions.Current, Is.Null);

        authorizationRevocationService.Verify(m => m.RevokeAsync(IdentityId, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Test]
    public async Task Should_refuse_an_incorrect_password_async()
    {
        await using var factory = GetFactory(new(), new());

        var client = GetClient(factory);

        var response = await SignInAsync(client, Base64Url(SHA256.HashData("verifier"u8.ToArray())), "incorrect-password");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Contain("The identity name or password is incorrect."));
    }

    [Test]
    [TestCase(ClientType.Public, true, false)]
    [TestCase(ClientType.Public, false, false)]
    [TestCase(ClientType.Confidential, true, false)]
    [TestCase(ClientType.Confidential, false, true, Description = "e.g. the OpenID Foundation conformance suite")]
    public async Task Should_require_pkce_async(ClientType clientType, bool requirePkceForConfidentialClients, bool accepted)
    {
        await using var factory = GetFactory(new(), new(), clientType: clientType, requirePkceForConfidentialClients: requirePkceForConfidentialClients);

        var response = await GetClient(factory).GetAsync(GetAuthorizeUrl(null));
        var outcome = $"{response.Headers.Location} {await response.Content.ReadAsStringAsync()}";

        if (accepted)
        {
            // on to the sign-in page
            Assert.That(response.Headers.Location?.ToString() ?? string.Empty, Does.Contain(AuthorizationServerDefaults.SignInPath), $"{(int)response.StatusCode} {outcome}");
        }
        else
        {
            Assert.That(outcome, Does.Contain("invalid_request"));
        }
    }

    [Test]
    public async Task Should_return_login_required_without_a_sign_in_when_prompt_is_none_async()
    {
        await using var factory = GetFactory(new(), new());

        var response = await GetClient(factory).GetAsync(GetAuthorizeUrl(Base64Url(SHA256.HashData("verifier"u8.ToArray())), "none"));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location?.Query, Does.Contain("error=login_required"));
    }

    [Test]
    public async Task Should_let_a_signed_in_identity_select_the_account_async()
    {
        await using var factory = GetFactory(new(), new());

        var client = GetClient(factory);
        var codeVerifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var codeChallenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));

        await RedeemAsync(client, await SignInAsync(client, codeChallenge), codeVerifier);

        // signed in, yet the identity is asked whether to continue as the current one
        var authorization = await client.GetAsync(GetAuthorizeUrl(codeChallenge, "select_account"));

        Assert.That(authorization.Headers.Location?.OriginalString, Does.StartWith($"{AuthorizationServerDefaults.SignInPath}?selectAccount=true"));

        var selectAccountPage = await FollowAsync(client, authorization);
        var html = await selectAccountPage.Content.ReadAsStringAsync();

        Assert.That(html, Does.Contain($"Continue as {IdentityName}"));
        Assert.That(html, Does.Contain("Use a different identity"));

        var returnUrl = QueryHelpers.ParseQuery(selectAccountPage.RequestMessage!.RequestUri!.Query)["returnUrl"].ToString();

        Assert.That(returnUrl, Does.Not.Contain("select_account"));

        // continuing returns to the authorization endpoint, which no longer asks
        var tokens = await RedeemAsync(client, await client.GetAsync(returnUrl), codeVerifier);

        Assert.That(tokens.GetProperty("access_token").GetString(), Is.Not.Empty);
    }

    [Test]
    public async Task Should_ask_for_consent_async()
    {
        await using var factory = GetFactory(new(), new(), ClientConsentType.Explicit);

        var client = GetClient(factory);
        var codeVerifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        var codeChallenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));

        var authorization = await SignInAsync(client, codeChallenge);

        Assert.That(authorization.Headers.Location?.OriginalString, Does.StartWith(AuthorizationServerDefaults.ConsentPath));

        var consentPage = await client.GetAsync(authorization.Headers.Location);
        var html = await consentPage.Content.ReadAsStringAsync();

        Assert.That(html, Does.Contain("Portal"));

        var fields = HiddenFieldRegex().Matches(html).ToDictionary(match => WebUtility.HtmlDecode(match.Groups[1].Value), match => WebUtility.HtmlDecode(match.Groups[2].Value));

        fields["__RequestVerificationToken"] = GetRequestVerificationToken(html);
        fields[ConnectEndpoints.ConsentField] = ConnectEndpoints.ConsentAccept;

        var tokens = await RedeemAsync(client, await client.PostAsync(ConnectEndpoints.AuthorizePath, new FormUrlEncodedContent(fields)), codeVerifier);

        Assert.That(tokens.GetProperty("access_token").GetString(), Is.Not.Empty);

        // consent is remembered
        Assert.That((await client.GetAsync(GetAuthorizeUrl(codeChallenge))).Headers.Location?.Query, Does.Contain("code="));
    }

    [GeneratedRegex("<input type=\"hidden\" name=\"([^\"]+)\" value=\"([^\"]*)\"")]
    private static partial Regex HiddenFieldRegex();

    private static async Task<JsonElement> TokenAsync(HttpClient client, Dictionary<string, string> parameters)
    {
        var response = await client.PostAsync(ConnectEndpoints.TokenPath, new FormUrlEncodedContent(parameters));
        var content = await response.Content.ReadAsStringAsync();

        Assert.That(response.IsSuccessStatusCode, Is.True, content);

        return JsonDocument.Parse(content).RootElement.Clone();
    }
}
