# Shuttle.Access OAuth2 / OpenID Connect authorization server: design

Status: **proposal** for the `oauth2-server` branch.

## 1. Goals and non-goals

**Goals**

- Shuttle.Access becomes a standards-compliant OAuth 2.x / OpenID Connect provider: discovery, JWKS, authorization code
  + PKCE, client credentials, refresh tokens, introspection, revocation, userinfo, end-session.
- One code base serves both purposes:
  - a zero-ceremony **development** profile, with development certificates, HTTP, seeded clients and long lifetimes;
  - a hardened **production** profile.
- The startup validator makes the two profiles mutually exclusive.
- The existing permission model (identity → roles → permissions, per tenant) and the session concept stay the source of
  authorization. OAuth2 is added as the *token issuance* surface.
- Existing downstream applications using `Shuttle.Access.AspNetCore` in delegated mode keep working **without any
  change**: they forward the new bearer token to `GET /v1/sessions/self` exactly as they forward tokens today.
- Opaque `Shuttle.Access token={GUID}` credentials keep working during migration.

**Non-goals (initially)**

- Dynamic client registration (RFC 7591), FAPI 2.0 certification, SAML, WS-Federation.
- Putting permissions inside tokens.

## 2. Library choice

[OpenIddict](https://github.com/openiddict/openiddict-core) (Apache-2.0, compatible with the repo's BSD-3-Clause). The
7.x line targets `net10.0` and is the current stable line; 8.0 is in preview. The latest stable 7.x release available
at implementation time is to be pinned.

| Package | Used by |
| --- | --- |
| `OpenIddict.AspNetCore` | `Shuttle.Access.WebApi`: server, ASP.NET Core host, validation (`UseLocalServer`) |
| `OpenIddict.EntityFrameworkCore` | `Shuttle.Access.SqlServer`: stores in `AccessDbContext` |
| `OpenIddict.Core` (transitive) | `Shuttle.Access.EventProcessing`: the client projection writes through the application store |

`Shuttle.Access.AspNetCore` and `Shuttle.Access.RestClient` must **not** take an OpenIddict dependency. They speak
plain OAuth2/OIDC using `Microsoft.IdentityModel.*`, so any downstream application stays free of it.

## 3. Project layout

The changes follow the existing mono-repo projects; no new package is strictly required.

| Project | Additions |
| --- | --- |
| `Shuttle.Access` | `Client` aggregate + `Events/Client.v1/*`; password hashing on `IHashingService`; `Query/Client` + `IClientQuery`; `AccessPermissions.Clients.*` |
| `Shuttle.Access.Application` | `Register/Set/Remove…Client` participants; `SessionRequest.UseAuthorizationServer(...)` |
| `Shuttle.Access.Messages` | `v1` client commands/events; `SessionDeleted` gains `ClientId` (optional) |
| `Shuttle.Access.EventProcessing` | `ClientHandler` projection → OpenIddict application store |
| `Shuttle.Access.SqlServer` | OpenIddict entities mapped into the `access` schema; `ClientQuery`; `SqlServerOAuthGrantRepository`; Data Protection key table; migrations |
| `Shuttle.Access.WebApi` | OpenIddict server registration; `ConnectEndpoints` (passthrough); Razor Pages sign-in UI; `ClientEndpoints`; `AuthorizationServerOptions` + validator; token-pruning hosted service |
| `Shuttle.Access.WebApi.Contracts` | `v1/Client*` contracts |
| `Shuttle.Access.AspNetCore` | Optional `Local` token-validation mode (discovery + JWKS) |
| `Shuttle.Access.RestClient` | `ClientCredentialsAuthenticationInterceptor` + `UseClientCredentialsAuthenticationProvider()` |
| `Shuttle.Access.Server` | Registers OpenIddict core + EF stores so `ClientHandler` can project under eventual consistency |
| `Shuttle.Portal` | OIDC code + PKCE sign-in (`oidc-client-ts`), tokens held in memory |

All new services, queries and repositories get an interface. Primary constructors are used without captured fields.
Convenience overloads go in `extension(...)` blocks in `<Interface>Extensions` classes. Async members take a trailing
`CancellationToken`. Date filters use the `…FromInclusive` / `…ToExclusive` naming.

## 4. Configuration: `Shuttle:Access:AuthorizationServer`

```json
{
  "Shuttle": {
    "Access": {
      "AuthorizationServer": {
        "Enabled": true,
        "Issuer": "https://access.example.com/",
        "AuthorizationCodeLifetime": "00:01:00",
        "AccessTokenLifetime": "00:10:00",
        "IdentityTokenLifetime": "00:10:00",
        "RefreshTokenLifetime": "14.00:00:00",
        "RefreshTokenReuseLeeway": "00:00:30",
        "UseReferenceRefreshTokens": true,
        "RequirePushedAuthorizationRequests": false,
        "AllowedCorsOrigins": [ "https://portal.example.com" ],
        "SigningCertificates": [ { "KeyVaultUri": "https://kv.vault.azure.net/", "CertificateName": "access-signing-2026" } ],
        "EncryptionCertificates": [ { "KeyVaultUri": "https://kv.vault.azure.net/", "CertificateName": "access-encryption-2026" } ],
        "SignIn": {
          "CookieName": "__Host-shuttle-access",
          "MaxFailedAttempts": 5,
          "LockoutDuration": "00:15:00"
        },
        "Development": {
          "Enabled": false,
          "UseDevelopmentCertificates": false,
          "AllowHttp": false
        },
        "SeedClients": []
      }
    }
  }
}
```

The `AuthorizationServerOptionsValidator` (`IValidateOptions<AuthorizationServerOptions>`) fails startup when any of
the following holds:

- `Issuer` is missing or not absolute, or is not `https` while `Development.AllowHttp` is `false`.
- `Development.Enabled` is `true` and `IHostEnvironment.IsProduction()`.
- Not in development, and no signing or encryption certificate is configured.
- In production, `AccessOptions.SystemAdministratorPassword` still equals the default `shuttle-admin`. This is checked
  by a separate startup check, because `AccessOptions` lives in another package.
- Lifetimes are non-positive, or `AccessTokenLifetime` exceeds 1 hour outside development.

The issuer is **always** taken from configuration (`SetIssuer`), never from the request `Host`. Behind a proxy,
`ForwardedHeadersOptions` is configured with known proxies or networks only.

## 5. OpenIddict registration (WebApi)

```c#
services.AddOpenIddict()
    .AddCore(options =>
    {
        options.UseEntityFrameworkCore()
            .UseDbContext<AccessDbContext>()
            .ReplaceDefaultEntities<Guid>();

        // Client secrets are verified with Shuttle.Access's own IHashingService.VerifyPassword (see §8).
        options.ReplaceApplicationManager(typeof(AccessApplicationManager<>));
    })
    .AddServer(options =>
    {
        options.SetIssuer(new Uri(serverOptions.Issuer));

        options
            .SetAuthorizationEndpointUris("connect/authorize")
            .SetPushedAuthorizationEndpointUris("connect/par")
            .SetTokenEndpointUris("connect/token")
            .SetIntrospectionEndpointUris("connect/introspect")
            .SetRevocationEndpointUris("connect/revoke")
            .SetUserInfoEndpointUris("connect/userinfo")
            .SetEndSessionEndpointUris("connect/endsession");

        options
            .AllowAuthorizationCodeFlow()
            .AllowClientCredentialsFlow()
            .AllowRefreshTokenFlow()
            .RequireProofKeyForCodeExchange();

        if (serverOptions.RequirePushedAuthorizationRequests)
        {
            options.RequirePushedAuthorizationRequests();
        }

        options.RegisterScopes(Scopes.OpenId, Scopes.Profile, Scopes.OfflineAccess, AccessScopes.Access);

        options
            .SetAuthorizationCodeLifetime(serverOptions.AuthorizationCodeLifetime)
            .SetAccessTokenLifetime(serverOptions.AccessTokenLifetime)
            .SetIdentityTokenLifetime(serverOptions.IdentityTokenLifetime)
            .SetRefreshTokenLifetime(serverOptions.RefreshTokenLifetime)
            .SetRefreshTokenReuseLeeway(serverOptions.RefreshTokenReuseLeeway);

        if (serverOptions.UseReferenceRefreshTokens)
        {
            options.UseReferenceRefreshTokens();
        }

        // Access tokens are signed JWTs that resource servers validate against the JWKS; they are not encrypted.
        options.DisableAccessTokenEncryption();

        if (serverOptions.Development.Enabled && serverOptions.Development.UseDevelopmentCertificates)
        {
            options.AddDevelopmentSigningCertificate().AddDevelopmentEncryptionCertificate();
        }
        else
        {
            foreach (var certificate in certificateProvider.GetSigningCertificates()) options.AddSigningCertificate(certificate);
            foreach (var certificate in certificateProvider.GetEncryptionCertificates()) options.AddEncryptionCertificate(certificate);
        }

        var aspNetCore = options.UseAspNetCore()
            .EnableAuthorizationEndpointPassthrough()
            .EnableTokenEndpointPassthrough()
            .EnableUserInfoEndpointPassthrough()
            .EnableEndSessionEndpointPassthrough()
            .EnableStatusCodePagesIntegration();

        if (serverOptions.Development.Enabled && serverOptions.Development.AllowHttp)
        {
            aspNetCore.DisableTransportSecurityRequirement();
        }
    })
    .AddValidation(options =>
    {
        options.UseLocalServer();
        options.UseAspNetCore();
    });
```

Points to confirm against the adopted OpenIddict version:

- the exact builder method names, especially for PAR and end-session;
- the `ReplaceApplicationManager` signature;
- the signing-credential selection order when several certificates are registered.

**Token pruning:** a `TokenPruningHostedService` (`BackgroundService` + `PeriodicTimer`, interval configurable) calls
`IOpenIddictTokenManager.PruneAsync` and `IOpenIddictAuthorizationManager.PruneAsync` with a threshold of
`now - 14 days`. Pruning is idempotent, so running it on several instances is harmless. This avoids pulling in the
Quartz integration.

## 6. Persistence

- OpenIddict's EF Core entities (`OpenIddictEntityFrameworkCoreApplication<Guid>` etc.) are mapped in
  `AccessDbContext.OnModelCreating` via `modelBuilder.UseOpenIddict<Guid>()`. Each is then re-mapped with `.ToTable(...)`
  into the `access` schema: `access.ClientApplication`, `access.ClientAuthorization`, `access.ClientScope`,
  `access.ClientToken`.
- An `OpenIddict_Migration` is added alongside the existing migrations.
- The **source of truth for clients is the event store** (`Client` aggregate, §7). `access.ClientApplication` is a
  projection that `ClientHandler` writes directly through `AccessDbContext` (`ClientApplicationExtensions.ApplyTo`), so
  secrets that have already been hashed are written verbatim (base64 of the `IHashingService` hash) and the row shares
  the client's `Id`. Removing a client deletes its tokens, authorizations and application row.
- `AccessApplicationManager<>` replaces OpenIddict's application manager: it verifies secrets with
  `IHashingService.VerifyPassword` and refuses a secret past its `secret_expires_at` property.
- Permissions are derived from the client: none unless it is `Active` with at least one grant type; then the token and
  revocation endpoints, introspection for confidential clients, the grant types, `rst:code`/authorization/end-session
  for `authorization_code` (with PKCE required) and `scp:` for each allowed scope.
- Authorizations and tokens are high-churn operational data and are **not** event-sourced.
- `SqlServerOAuthGrantRepository` (`IOAuthGrantRepository`) replaces `UseInMemoryOAuthGrantRepository()`:
  - grants go to the `access.OAuthGrant` table with a 10-minute expiry;
  - `GetAsync` **deletes** the row in the same transaction, so each grant can be used once;
  - this fixes upstream sign-in behind a load balancer.
- ASP.NET Core Data Protection (sign-in cookie, antiforgery):
  - keys are kept with `PersistKeysToDbContext<AccessDbContext>()`, which needs
    `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore`;
  - they are protected with `ProtectKeysWithAzureKeyVault(...)` or `ProtectKeysWithCertificate(...)` outside
    development;
  - `SetApplicationName("Shuttle.Access")` is set.

## 7. Client (application) model — implemented in phase 2

Implemented as designed, with these differences:

- The editable configuration (display name, identity, grant types, scopes, JSON Web Key Set) is replaced as a whole
  through `PUT /v1/clients/{id}/configuration` (`SetClientConfiguration`). Redirect and post-logout redirect URIs are
  added and removed one at a time (`AddClientRedirectUri` / `RemoveClientRedirectUri`, with a `ClientRedirectUriType`)
  through `POST`/`DELETE /v1/clients/{id}/redirect-uris` and `.../post-logout-redirect-uris`.
  The aggregate's `Configure` emits only the `…Added`/`…Removed`/`…Set` events for what changed, so the event stream
  is the same as with separate `PATCH` endpoints. `IdentitySet` was added so the identity can change after registration.
- Status (`SetClientStatus`: active, deactivated, removed) and secret (`SetClientSecret`) are separate commands.
- A client is active once registered (`Registered` sets the status; there is no `Activated` event at registration).
  Completeness (a grant type, a redirect URI for `authorization_code`, a credential for a confidential client) is not
  checked at registration or activation: the token and authorization requests refuse a client that lacks what they
  need. `Activated` / `Deactivated` remain for switching a client off and on.
- The rules live in `Client.GetConfigurationErrors`, which the endpoints call before dispatching, so a broken rule is
  a `400` even under eventual consistency; the aggregate applies the same check.
- `ClientHandler` projects into Shuttle.Access's own `access.Client` table (collections as JSON columns, secret hash
  included but never returned by `IClientQuery`), and also into OpenIddict's `access.ClientApplication` (§6). A
  custom `IOpenIddictApplicationStore` over `access.Client` was considered, but OpenIddict's EF Core token and
  authorization stores require their own application entities, so the projection writes those instead.
- `http` redirect URIs and seed clients come from `Shuttle:Access:ClientRegistration` (`AllowHttpRedirectUris`,
  `SeedClients`) in `AccessOptions`, since `ConfigureApplicationParticipant` seeds them; `AuthorizationServerOptions`
  (phase 3) does not carry them. The production check refuses both `http` redirect URIs and fixed seed secrets.
- Published integration events: `ClientRegistered`, `ClientStatusSet`, `ClientRemoved`.
- Dates use `DateTimeOffset` and the "At" naming: `SecretSet` carries `SetAt`/`ExpiresAt`, and the client read model and
  contract expose `SecretSetAt`/`SecretExpiresAt`. The `access.OAuthGrant` table uses `RegisteredAt`/`ExpiresAt`.


### Aggregate `Shuttle.Access.Client` (`Events/Client.v1`)

| Event | Payload |
| --- | --- |
| `Registered` | `ClientId` (unique, keyed through `IIdKeyRepository` like identities), `DisplayName`, `ClientType` (`Public`/`Confidential`), `ApplicationType` (`Web`/`Native`), `ConsentType` (`Implicit`/`Explicit`), `IdentityId?` |
| `DisplayNameSet` | `DisplayName` |
| `RedirectUriAdded` / `RedirectUriRemoved` | `Uri` |
| `PostLogoutRedirectUriAdded` / `PostLogoutRedirectUriRemoved` | `Uri` |
| `GrantTypeAdded` / `GrantTypeRemoved` | `GrantType` |
| `ScopeAdded` / `ScopeRemoved` | `Scope` |
| `SecretSet` | `SecretHash` (already hashed with `IHashingService.HashPassword`), `SetAt`, `ExpiresAt?` |
| `JsonWebKeySetSet` | `Jwks` (public keys only, for `private_key_jwt`) |
| `Activated` / `Deactivated` / `Removed` | — |

**Invariants**, enforced in the aggregate:

- **Redirect URIs:** absolute, no fragment, no wildcard.
- **Scheme:**
  - `https` for `Web`;
  - for `Native`, `https`, a private-use scheme or an `http://127.0.0.1`/`[::1]` loopback (RFC 8252);
  - `http` is allowed only when the development profile is active, which the participant checks, not the aggregate.
- **Public clients:**
  - cannot hold a secret or the `client_credentials` grant;
  - must use authorization code + PKCE.
- **Confidential clients:** need a secret **or** a JWKS to authenticate; one without either is refused at the token
  endpoint (not enforced at registration or activation).
- **Client credentials:** `client_credentials` requires `IdentityId`. The service acts *as* that identity, so its
  permissions come from the identity's roles: there is no parallel permission system for machines.
- **Secrets:** **never** stored or sent in plaintext in any event or message. The plaintext secret is generated by the
  participant, hashed, and returned exactly once in the HTTP response.

### Projection `ClientHandler`

Maps the aggregate to an `OpenIddictApplicationDescriptor`-equivalent row:

- `ClientType`, `ApplicationType`, `ConsentType`, `DisplayName`, `RedirectUris`, `PostLogoutRedirectUris`, `JsonWebKeySet`;
- `Permissions`:
  - `ept:authorization`, `ept:token`, `ept:revocation`, `ept:introspection` (confidential only), `ept:end_session`;
  - `gt:*` per grant, `rst:code`, `scp:*` per scope;
- `Requirements`: `ft:pkce` always, `ft:par` when PAR is required.

`Deactivated`/`Removed` clear the permissions and revoke the client's authorizations. Revocation runs in the WebApi via
a Hopper `ClientDeactivated` message, not inside the projection.

### Endpoints (`ClientEndpoints`)

| Endpoint | Permission |
| --- | --- |
| `POST /v1/clients/search` | `access://clients/view` |
| `GET /v1/clients/{id}` | `access://clients/view` |
| `POST /v1/clients` | `access://clients/register` |
| `PATCH /v1/clients/{id}/...` (display name, redirect URIs, grants, scopes, status) | `access://clients/manage` |
| `POST /v1/clients/{id}/secret` → `{ secret }` returned **once** | `access://clients/manage` |
| `DELETE /v1/clients/{id}` | `access://clients/manage` |

All are `RequireSystemPermission`, since clients are not tenant-owned. Mutations go through `MessageDispatcher`, as
everything else does.

### Seeding

`ConfigureApplicationParticipant` registers the first-party `shuttle-portal` client:

- public;
- code + PKCE + refresh;
- implicit consent;
- redirect and post-logout URIs taken from `AuthorizationServer:SeedClients`.

`SeedClients` entries are applied idempotently. In development they may include a confidential test service with a
fixed secret; the validator refuses fixed secrets outside development.

## 8. Credential hashing (prerequisite) — implemented in phase 1

Password hashing lives on the existing `IHashingService` (`Shuttle.Access`), next to the fast `Sha256` used for session
tokens. It is used for identity passwords now, and is intended for client secrets as well:

```c#
public interface IHashingService
{
    byte[] HashPassword(string password);
    byte[] Sha256(string value);
    PasswordVerificationResult VerifyPassword(byte[] passwordHash, string password); // Failed | Success | SuccessRehashNeeded
}
```

`HashingService` takes an optional `IOptions<AccessOptions>`, for the iteration count. It is registered by `AddAccess()`.

- **Format:** a self-describing 53-byte value: `0x01` (PBKDF2-HMAC-SHA512), a big-endian `uint32` iteration count, a
  16-byte random salt and a 32-byte derived key. It uses `Rfc2898DeriveBytes.Pbkdf2` and
  `CryptographicOperations.FixedTimeEquals`.
- **No new events or messages:** this deliberately departs from the original proposal of string-based v2 events. The
  existing `byte[] PasswordHash` properties carry the new format unchanged, so the event schema and the Hopper message
  contracts stay compatible. A later Argon2id scheme can take format byte `0x02`.
- **Legacy hashes:** a 32-byte value is a legacy unsalted SHA-256 hash. It verifies with `SuccessRehashNeeded`, and
  `AuthenticationService` then appends a `PasswordSet` with a new hash. A failed upgrade is logged and does not fail the
  sign-in.
- **Iteration count:** `AccessOptions.PasswordHashIterations` defaults to 210,000, with a minimum of 100,000. Hashes
  made with fewer iterations are also upgraded on sign-in.
- **Domain:** `Identity.PasswordMatches(byte[])` has been replaced by
  `Identity.VerifyPassword(IHashingService, string)`.
- **Generated passwords:**
  - they are no longer persisted or published;
  - `Identity.Register(...)` and `Application.RegisterIdentity` no longer take one;
  - the message, event and contract properties are `[Obsolete]` and ignored;
  - the `access.Identity.GeneratedPassword` column is dropped
    (`20261218120000_GeneratedPasswordDropOAuthGrant_Migration`).
- **Existing streams with a plaintext `GeneratedPassword`:**
  - the affected identities should have their password reset;
  - purging the historical events is still a compliance decision, and needs a one-off offline rewrite of the store.
- `HashingService.Sha256` stays for opaque session-token lookup only. Those tokens are high-entropy random values, so a
  fast hash is appropriate there.

## 9. Sign-in UI (issuer origin)

The interactive login must run on the issuer's origin so that the sign-in cookie is first-party and the browser never
sees credentials or tokens in JavaScript. It is implemented as **Razor Pages inside `Shuttle.Access.WebApi`**
(`AddRazorPages()`), deliberately minimal, styled with a single static stylesheet.

| Page | Purpose |
| --- | --- |
| `GET/POST /signin` | Identity name + password form (only when `ApiOptions.AllowPasswordAuthentication`), plus one button per `Shuttle.OAuth` provider |
| `GET /signin/external/{provider}` | Starts the upstream flow: `IOAuthService.AuthenticateAsync(provider, "{issuer}/signin/callback", { returnUrl })` |
| `GET /signin/callback` | `IOAuthService.GetDataAsync` → identity name; registers it if unknown and `OAuthRegisterUnknownIdentities`; signs in the cookie; redirects to `returnUrl` |
| `GET/POST /consent` | Only for clients with `ConsentType = Explicit` |
| `GET /signout` | Confirmation page for RP-initiated logout without `id_token_hint` |

**Cookie scheme `Shuttle.Access.SignIn`:**

- named `__Host-shuttle-access`, `HttpOnly`, `Secure`, `SameSite=Lax`, `Path=/`;
- sliding expiration equal to `AccessOptions.SessionDuration`;
- claims: `sub` (identity id), `name`, `sid` (Access session id), `amr` (`pwd` or `ext:{provider}`).

**Protections:**

- antiforgery on every POST;
- `returnUrl` accepted only if `Url.IsLocalUrl` holds;
- the response headers `Content-Security-Policy: default-src 'self'; frame-ancestors 'none'`,
  `Referrer-Policy: no-referrer` and `X-Content-Type-Options: nosniff`;
- the CSP for the page is very strict, because there are no scripts.

**Brute-force defence:**

- The ASP.NET Core rate limiter applies a `signin` fixed-window policy, partitioned by client IP, on `/signin` and
  `/connect/token`.
- Per-identity lockout uses `IDistributedCache` (SQL Server distributed cache in the `access` schema): after
  `MaxFailedAttempts` failures, sign-in is refused for `LockoutDuration`.
- The response is the same generic error whether the identity is unknown, locked or the password is wrong.
- `AccessOptions.Authenticated`/`AuthenticationFailed` are published for auditing.

**Account state:**

- every sign-in path (password, external, token refresh, client credentials) checks that the identity is **activated
  and not removed**;
- the check lives in `SessionRequestParticipant`, so the existing `POST /v1/sessions` gains it too.

## 10. Passthrough endpoint logic (`ConnectEndpoints`)

### `/connect/authorize` (GET/POST)

1. `request = httpContext.GetOpenIddictServerRequest()`.
2. Authenticate the `Shuttle.Access.SignIn` cookie. If it is absent, or `prompt=login`, or `max_age` is exceeded, issue
   `Challenge` to `/signin?returnUrl={original authorize URL}`. For `prompt=none`, return `login_required` instead.
3. Load the identity by `sub` and check activated and not removed. On failure, sign out the cookie and return
   `access_denied`.
4. Load the client (`IOpenIddictApplicationManager.FindByClientIdAsync`). For explicit consent with no permanent
   authorization, redirect to `/consent`.
5. Register or renew the Access session:
   `new SessionRequest(identityName).WithApplication(request.ClientId).UseAuthorizationServer(authorizationId)`.
   - This is a new request type: it registers or renews `Session` and the per-client `SessionToken` row, sets
     `TokenHash = SHA256(authorizationId)`, and does **not** mint an opaque token.
   - The `SessionToken` row is the link between an Access session and an OpenIddict authorization.
6. Build a `ClaimsIdentity` (`OpenIddictServerAspNetCoreDefaults.AuthenticationType`):
   - `sub`, `name`, `preferred_username` and `sid`, plus `amr` and `auth_time`;
   - `SetScopes(request.GetScopes() ∩ client scopes)`;
   - `SetResources(...)` from the scopes, giving `aud = shuttle-access` for the `access` scope;
   - `SetAuthorizationId(...)`.
7. Destinations:
   - `name` and `preferred_username` go to the access token, and to the identity token when `profile` is granted;
   - `sid` goes to both tokens;
   - `amr` and `auth_time` go to the identity token.
8. `Results.SignIn(principal, authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme)`.

Tokens are **tenant-agnostic**, exactly like today's sessions: the `Shuttle-Access-Tenant-Id` header keeps selecting
the active tenant and is validated against the session's tenants. No tenant picker is needed in the flow.

### `/connect/token`

- **`authorization_code` / `refresh_token`:**
  - authenticate the OpenIddict principal;
  - re-load the identity and check activated and not removed;
  - check that the Access session behind `sid` still exists, returning `invalid_grant` when it has been deleted, which
    is how "delete session" becomes "log out everywhere";
  - renew the session expiry;
  - re-issue the principal with up-to-date `name`.
- **`client_credentials`** (implemented in phase 3):
  - OpenIddict has already authenticated the client (secret, expiry) and checked its grant type and scope permissions;
  - load the client (`Active`, with an `IdentityId`) and its identity;
  - register or renew the identity's session through `SessionRequest(...).UseDirect()`, so the usual eligibility rules
    (e.g. activation) apply;
  - issue a principal with `sub = identityId`, `name`, `sid` and the requested scopes; the `access` scope adds the
    `shuttle-access` resource (audience);
  - no refresh token.

### `/connect/userinfo`

`sub` and `name` always; `preferred_username` with `profile`; `email` with `email` only when the identity name is a
validated e-mail (future flag).

### `/connect/endsession`

- sign out the cookie;
- delete the Access session for `sid` (existing `DeleteSelf` logic → `SessionDeleted` published);
- revoke the authorizations linked to that session (`IOpenIddictAuthorizationManager.TryRevokeAsync`);
- `SignOut` with OpenIddict, which validates `post_logout_redirect_uri` against the client.

### Session deletion → token revocation

`DELETE /v1/sessions/{id}`, `DELETE /v1/sessions` and `DELETE /v1/sessions/self` additionally revoke every
authorization whose id hash is held in that session's `SessionToken` rows. With reference refresh tokens this takes
effect immediately for refresh. Access tokens remain valid until they expire (≤ 10 minutes), unless the resource
server uses delegated mode or listens for `SessionDeleted` (§11).

## 11. Resource-server side

### Inside Shuttle.Access (`AccessSessionResolver`)

- A `Bearer` token whose `iss` equals the configured issuer is validated in-process by OpenIddict validation
  (`UseLocalServer`), with no JWKS HTTP round trip.
- `aud` must contain `shuttle-access`.
- The session is resolved by the identity name, through the same path as external issuers (phase 3); resolution by
  `sid` follows in phase 5.
- External issuers keep going through `JwtService`, which gets the following hardening:
  - `ConfigurationManager<OpenIdConnectConfiguration>` per issuer (`Microsoft.IdentityModel.Protocols.OpenIdConnect`)
    with `RefreshOnIssuerKeyNotFound = true`, so issuer key rotation no longer breaks sign-in until the cache expires;
  - a new `IssuerOptions.RequireAudience`, defaulting to `true`;
  - claims are read only **after** validation (today `GetIdentityNameAsync` runs before `ValidateTokenAsync`);
  - `InsecureModeEnabled` is either renamed to `LogTokenPayloads` or removed. The README currently says it bypasses
    signature validation, which it does not.

### Downstream applications (`Shuttle.Access.AspNetCore`)

- **`Delegated` (default, unchanged):** the bearer token is forwarded to `GET /v1/sessions/self`. Downstream
  applications need **no change** to accept the new tokens.
- **`Local` (new, opt-in):**
  - the token is validated locally against `{BaseAddress}/.well-known/openid-configuration` + JWKS, using
    `ConfigurationManager`;
  - permissions are then fetched once per `sid` from `/v1/sessions/self` and cached in `IDelegatedSessionCache`;
  - the existing `AddAccessSessionCacheInvalidation()` Hopper subscription evicts the entry on `SessionDeleted` and on
    role or permission changes, and records the `sid` as revoked until the token's `exp`, so revocation is near
    real-time without a per-request call.

```c#
builder.Services.AddAccessAuthorization(options =>
{
    options.BaseAddress = "https://access.example.com";
    options.TokenValidation = AccessTokenValidation.Local; // Delegated (default) | Local
    options.Audience = "shuttle-access";
});
```

### Outbound (`Shuttle.Access.RestClient`)

```c#
builder.Services
    .AddAccessClient(options => options.BaseAddress = "https://access.example.com")
    .UseClientCredentialsAuthenticationProvider(providerBuilder =>
    {
        configuration.GetSection(ClientCredentialsAuthenticationInterceptorOptions.SectionName).Bind(providerBuilder.Options);
    });
```

- The options are `ClientId`, `ClientSecret`, `Scope` (default `access`), `TenantId?` and an optional `TokenEndpoint`;
  renewal uses `AccessClientOptions.RenewToleranceTimeSpan`. `ClientCertificate` (`private_key_jwt`) is deferred.
- The token endpoint comes from discovery unless `TokenEndpoint` is set.
- The token is cached and renewed under a `SemaphoreSlim`, as `PasswordAuthenticationInterceptor` already does.
- `PasswordAuthenticationInterceptor` is marked `[Obsolete]` once client credentials ship.

## 12. Portal

- Uses `oidc-client-ts` with `response_type=code`, PKCE S256, scopes `openid profile offline_access access`.
- Uses `userStore: new WebStorageStateStore({ store: new InMemoryWebStorage() })`, so no tokens go into `localStorage`.
- Silent renewal goes through the rotated refresh token.
- `stores/session.ts` sends `Authorization: Bearer {access_token}`; the tenant header is unchanged.
- `SignIn.vue` / `OAuth.vue` are replaced by a redirect to `/connect/authorize` and a `/signin-callback` route. Upstream
  providers are now offered on the issuer's sign-in page.
- **Production option (recommended by the IETF "OAuth 2.0 for Browser-Based Applications" BCP):** a thin
  backend-for-frontend (BFF):
  - the BFF holds the tokens server-side;
  - the Portal only has a `SameSite=Strict` session cookie.
  - The OIDC client design above is a stepping stone, so the BFF can come later without server changes.

## 13. Cross-cutting hardening

| Item | Change |
| --- | --- |
| CORS | Replace `AllowAnyOrigin()` with an `ICorsPolicyProvider` that allows `AllowedCorsOrigins` plus the origins of active clients' redirect URIs; cached, with the cache evicted on client events |
| HTTPS | `UseHsts()` + `UseHttpsRedirection()` outside development; `RequireHttpsMetadata` everywhere except development |
| Legacy surfaces | `ApiOptions.AllowPasswordAuthentication` and a new `ApiOptions.AllowLegacyOAuthSession` (`/v1/oauth/session/...`) both default to `false` in production configuration once the Portal is migrated |
| Default admin | Startup refuses `SystemAdministratorPassword == "shuttle-admin"` in production |
| Keys | Signing/encryption certificates in Key Vault. To rotate, add the new certificate (published in JWKS), wait for at least the JWKS cache period plus the access-token lifetime, make it the signing key, then remove the old one after the longest token lifetime |
| Audit | Publish `IdentityAuthenticated`, `IdentityAuthenticationFailed`, `ClientAuthenticated`, `TokenIssued` (no token values) on Hopper for SIEM consumption |
| Logging | Never log tokens, codes, secrets or `Authorization` headers; Serilog destructuring policy to redact |

## 14. Development profile

```json
"AuthorizationServer": {
  "Enabled": true,
  "Issuer": "http://localhost:5599/",
  "Development": { "Enabled": true, "UseDevelopmentCertificates": true, "AllowHttp": true },
  "AccessTokenLifetime": "01:00:00",
  "SeedClients": [
    { "ClientId": "shuttle-portal", "Type": "Public", "RedirectUris": [ "http://localhost:5173/signin-callback" ], "PostLogoutRedirectUris": [ "http://localhost:5173/" ] },
    { "ClientId": "local-service", "Type": "Confidential", "Secret": "local-service-secret", "IdentityName": "local-service", "GrantTypes": [ "client_credentials" ] }
  ]
}
```

Development certificates are stored in the current user's certificate store by OpenIddict. Scalar can be configured
with the `shuttle-portal` client for interactive testing.

## 15. Testing

- **Unit** (`Shuttle.Access.Tests`, NUnit, `…Fixture`):
  - `HashingServiceFixture`: round trip, legacy SHA-256 detection, rehash flag, timing-safe compare path;
  - `ClientFixture`: aggregate invariants (redirect URI rules, public vs confidential, `client_credentials` needs an
    identity);
  - `AuthorizationServerOptionsValidatorFixture`: development-in-production refusal, issuer rules;
  - `SessionRequestParticipantFixture`: inactive and removed identities refused on every request type.
- **Integration** (`Shuttle.Access.Tests.Integration`, `WebApplicationFactory`):
  - client credentials → call `/v1/sessions/self` with the bearer token;
  - authorization code + PKCE: cookie sign-in, authorize, token, userinfo;
  - refresh rotation, plus **reuse detection** revoking the token family;
  - session delete → refresh fails with `invalid_grant`;
  - deactivated client → token request fails;
  - redirect URI mismatch, missing PKCE, `plain` PKCE all rejected;
  - rate limiter and lockout.
- **Conformance:** run the OpenID Foundation conformance suite (Docker) against a staging deployment, covering the
  *Basic OP*, *Config OP* and *RP-Initiated Logout* profiles, before declaring production readiness.

## 16. Delivery phases

| Phase | Scope | Exit criteria |
| --- | --- | --- |
| 1. Hardening (**done**) | Password hashing on `IHashingService` (self-describing hash, no new events) + rehash-on-login; `GeneratedPassword` removal; activation checks; rate limit + lockout; CORS; default-admin check; SQL OAuth grant repository; `JwtService` fixes | All existing tests green; new fixtures green |
| 2. Clients (**done**) | `Client` aggregate, events, projection, query, endpoints, contracts, Portal client screens, seeding | Clients manageable end-to-end in both consistency modes |
| 3. Machine-to-machine (**done**) | OpenIddict server: discovery, JWKS, `/connect/token` client credentials, introspection, revocation, pruning; `UseClientCredentialsAuthenticationProvider` | A downstream API secured with **unchanged** `Shuttle.Access.AspNetCore` accepts a client-credentials token |
| 4. Interactive (**done**) | Sign-in Razor Pages, upstream providers via issuer, authorize, refresh, userinfo, end-session; session ↔ authorization linkage; Portal on code + PKCE | Portal signs in and out via OIDC; session deletion logs out everywhere |
| 5. Resource servers (**done**) | `Local` validation mode with event-driven revocation; `AccessSessionResolver` `sid` resolution | Load test shows no per-request call to Access in `Local` mode |
| 6. Production readiness (**done**, staging run pending) | Key Vault certificates + rotation runbook, Data Protection key ring, conformance suite, Pendel documentation | Conformance profiles passed on staging |

### Phase 4 as implemented

The phase follows §9, §10 and §12, with these differences:

- **Session ↔ authorization linkage** uses the subject and `sid` instead of a `SessionToken` row holding
  `SHA256(authorizationId)`. An identity holds a single session (`UX_Session_IdentityId`), so:
  - the authorize endpoint creates (or reuses) one permanent authorization per identity and client;
  - the authorize and token endpoints refuse a `sid` whose session no longer exists, as does `AccessSessionResolver`
    for the server's own access tokens (resolution by `sid` is therefore already in place, ahead of phase 5);
  - `ISessionTerminationService` (used by `DELETE /v1/sessions/{id}`, `DELETE /v1/sessions/self` and
    `/connect/endsession`) revokes by subject through `IAuthorizationRevocationService`. `DELETE /v1/sessions` (all
    sessions) does not revoke, since the `sid` check already refuses every token issued for the deleted sessions.
  - The client's session token is still registered (`SessionRequest(...).WithApplication(clientId).UseDirect()`), so
    the sessions view lists the clients using a session.
- **Lockout** reuses the phase 1 `ISignInLockout` (through `SessionRequest.UsePassword`) rather than a distributed
  cache.
- **Consent and sign-out confirmation** are posted, with the original request and an antiforgery token, back to
  `/connect/authorize` and `/connect/endsession`, since only those endpoints can complete the OpenIddict request.
- **Pushed authorization requests** are not enabled yet.
- **Portal:** the access token is sent as `Bearer` to every API. Tokens live in memory only, so a reload goes through
  `/connect/authorize` again, which returns at once while the issuer's sign-in cookie is valid (the original route is
  restored). Tenants come from the new `GET /v1/sessions/self/tenants`; the issuer from
  `ServerConfiguration.AuthorizationServerIssuer`. The Portal's legacy sign-in (its password form, `/oauth` callback
  and `VITE_ACCESS_USE_AUTHORIZATION_SERVER`) has since been removed: the Portal requires the authorization server.
- **Development seed:** `shuttle-portal` (public, `authorization_code` + `refresh_token`, redirect URI
  `http://localhost:3005/signin-callback`) in `appsettings.Development.json`.

### Phase 5 as implemented

- `AccessAuthorizationOptions.TokenValidation = Local` selects `LocalSessionResolver`. It validates tokens through
  `IAccessTokenValidator` (`ConfigurationManager<OpenIdConnectConfiguration>` + `JsonWebTokenHandler`, refreshing the
  key set on an unknown key) and caches the session in `IDelegatedSessionCache` under `sid:{sid}`.
- `IRevokedSessionStore` records `SessionDeleted` sessions (and the time of `AllSessionsDeleted`) for
  `RevokedSessionRetention`; `SessionCacheInvalidationHandler` feeds it.
- Credentials that are not the server's bearer tokens fall back to `DelegatedSessionResolver`.
- `sid` resolution in `AccessSessionResolver` was already delivered in phase 4.
- The exit criterion is covered by `LocalTokenValidationFixture` (101 requests over two tokens of one session make one
  call to `GET /v1/sessions/self`) rather than a load test.
- `Shuttle.Access.AspNetCore` now references `Microsoft.IdentityModel.Protocols.OpenIdConnect` and
  `Microsoft.IdentityModel.JsonWebTokens` 8.25.0, and pins `Microsoft.Bcl.Cryptography` 10.0.16.

### Phase 6 as implemented

- Certificates also come from Azure Key Vault (`KeyVaultUri`, `CertificateName`, optional `Version`) through
  `CertificateClient.DownloadCertificate` and `DefaultAzureCredential`. The format in §4 is kept, plus `Version`.
- Signing-credential selection was confirmed with a probe: OpenIddict puts the certificate that expires last first,
  and not-yet-valid certificates last. A newly added certificate would therefore sign at once. `ActivateAt` plus
  `CertificateActivationHandler` (a `GenerateTokenContext` handler after `AttachSecurityCredentials`, using
  `ICertificateActivationSchedule`) keeps a certificate publish-only until then, for signing and encryption alike. This
  gives the rotation in §13 without a second deployment.
- The Data Protection key ring is stored in `access.DataProtectionKey` (`AccessDbContext : IDataProtectionKeyContext`,
  migration `DataProtectionKey_Migration`). It is protected with a Key Vault key or a certificate (with
  `PreviousCertificates`), and both are required outside development.
- `Api:ForwardedHeaders` (`KnownProxies` / `KnownNetworks`) and `UseHsts()` outside development.
  `UseHttpsRedirection()` was left out: TLS ends at the proxy.
- PKCE: public clients carry the per-client PKCE requirement (projection). `RequirePkceForConfidentialClients`
  (default `true`) extends it to every client and is switched off only for the conformance suite.
- `conformance/` holds the staging overlay (two confidential clients for the hosted suite), the suite configuration
  and the procedure for the Basic OP, Config OP and RP-Initiated Logout plans.
- The exit criterion (the profiles passed on staging) needs a staging deployment and is outstanding.

### Multi-factor authentication (after phase 6)

- TOTP (RFC 6238) for the password sign-in; see the README "Multi-factor authentication" section for the behaviour and
  endpoints.
- Identity v1 events:
  - `AuthenticatorRegistered`: the protected secret and the recovery code hashes;
  - `AuthenticatorRemoved`;
  - `AuthenticatorUsed`: the time step, which prevents replay;
  - `RecoveryCodeUsed`;
  - `RecoveryCodesRegistered`.
- These are written straight to the identity's stream, as a password change is. Two sign-ins racing with the same
  code fail on the stream version, so the code is still used only once.
- `IAuthenticationService.AuthenticateAsync(identityName, password, oneTimeCode)` and `VerifySecondFactorAsync`. The
  former two-argument call is now an extension method (password only).
- `AuthenticationResult.Status` is one of `Failed`, `Authenticated` or `SecondFactorRequired` (only for an identity with
  a registered authenticator; authenticators are registered from the profile, never during a sign-in).
- The interactive sign-in keeps the verified password in a 5-minute, encrypted, `SameSite=Strict` cookie scoped to
  `/signin` (`IPendingSignInService`) until the second factor is verified. Nothing is signed in before then.
- Secrets are protected with Data Protection (`IAuthenticatorSecretProtector`, purpose `Shuttle.Access.Authenticator.v1`).
- Migration `IdentityAuthenticator_Migration` adds `access.Identity.AuthenticatorRegisteredAt`.

### Version impact (suggested, not applied)

- `Shuttle.Access.*`: a **major** bump. The reasons are:
  - new v2 events and a changed password-hash representation;
  - the obsolete `GeneratedPassword` contract;
  - new required migrations.
- `Shuttle.OAuth`: a minor bump, only if the SQL grant repository is placed there instead of in
  `Shuttle.Access.SqlServer`.
- `Shuttle.Portal`: a major bump for the sign-in flow change.
