# Shuttle.Access

An Identity and Access Management (IAM) platform providing fine-grained permissions in a session-based, multi-tenant
environment.  Identities may sign in using an identity name and password, or through a generic OAuth mechanism.

Shuttle.Access consists of a message-processing server, a restful web API, a Vue management front-end, and the NuGet
packages that secure *your* endpoints against it.

## Packages

The two client packages have a clean split of responsibility and neither references the other.  Pick whichever
matches what you are doing; a web API that does both takes both.  `Shuttle.Access.TenantAccess` builds on the two, for an
application whose support staff may only use the data of a tenant with its permission.

| Package | Direction | Purpose |
| --- | --- | --- |
| `Shuttle.Access.AspNetCore` | **inbound** | Secures *your* endpoints against the caller's credential — authentication handler, authorization middleware, and the `RequirePermission` / `RequireSession` requirements. |
| `Shuttle.Access.RestClient` | **outbound** | Calls the Shuttle.Access web API as *your own* identity via `IAccessClient`.  Depends on nothing but the contracts, so it works from a console application. |
| `Shuttle.Access.TenantAccess` | both | Requires a [tenant access grant](#requiring-grants-in-a-web-api) before a session in the system tenant may use the data of another tenant in *your* web API. |
| `Shuttle.Access.WebApi.Contracts` | — | Request/response contracts for the web API. |
| `Shuttle.Access.Messages` | — | Messages published/consumed by the Shuttle.Access server. |

```shell
dotnet add package Shuttle.Access.AspNetCore   # to secure your endpoints
dotnet add package Shuttle.Access.RestClient   # to call Shuttle.Access as yourself
dotnet add package Shuttle.Access.TenantAccess # to require tenant access grants
```

## Securing an endpoint

`Shuttle.Access.AspNetCore` on its own is enough — securing endpoints needs no REST client:

```c#
builder.Services
    .AddAccessAuthorization(options =>
    {
        builder.Configuration.GetSection(AccessAuthorizationOptions.SectionName).Bind(options);

        options.BaseAddress = "http://localhost:5599";   // the Shuttle.Access web API
    });

// ...

app.UseAccessAuthorization();
```

There is nothing to configure beyond the address of the Shuttle.Access web API.  Your application never inspects the
credential it receives — it forwards the caller's `Authorization` header to `GET /v1/sessions/self` and takes the
session Shuttle.Access returns.  **Shuttle.Access is the only place where issuers and tokens are validated**, so
security configuration lives in one deployment instead of being duplicated across every application that trusts it.

A caller presents either a Shuttle.Access session token or a JSON Web Token in the `Authorization` header:

``` http
Authorization: Shuttle.Access token={GUID}
Authorization: Bearer {jwt}
```

An optional `Shuttle-Access-Tenant-Id` header selects the tenant; when it is absent the configured
`AccessOptions.SystemTenantId` is used.

### Validating access tokens locally

The resolved session is cached per `Authorization` header, so an identical credential is not sent to Shuttle.Access
on every request.  With the [authorization server](#authorization-server) enabled, an application can go further and
validate its access tokens itself:

```c#
builder.Services.AddAccessAuthorization(options =>
{
    options.BaseAddress = "https://access.example.com";
    options.TokenValidation = AccessTokenValidation.Local; // Delegated (default) | Local
});

// alongside the application's Hopper configuration
hopperBuilder.AddAccessSessionCacheInvalidation();
```

- A bearer token of the authorization server is validated in-process (signature, issuer, lifetime and the
  `shuttle-access` audience) against `{BaseAddress}/.well-known/openid-configuration` and its key set, which are cached
  and re-fetched when the server rotates its keys.  An invalid token never reaches Shuttle.Access.
- The session, with its permissions, is fetched from `GET /v1/sessions/self` once per session id (`sid`) and cached,
  so renewed tokens of the same session need no call either: Shuttle.Access is called once per session, not per
  request.
- `AddAccessSessionCacheInvalidation()` keeps that cache correct: `SessionRefreshed` (e.g. a role's permissions
  changed) reloads the session, and `SessionDeleted` / `AllSessionsDeleted` refuse the session's tokens at once, even
  though they have not expired.  Without the subscription a change is noticed when the cache entry expires
  (`SessionCacheDuration`).
- Session tokens (`Shuttle.Access token=...`) and tokens of other issuers are still delegated.

## Calling Shuttle.Access as yourself

Securing endpoints answers "who is calling me?".  A separate question — "who am *I*, and what may I do?" — is what
`Shuttle.Access.RestClient` is for.  It always calls the web API under your application's own identity, so an
authentication provider is required; without one there would be no credential to send.

```c#
builder.Services
    .AddAccessClient(options =>
    {
        options.BaseAddress = "http://localhost:5599";
    })
    .UsePasswordAuthenticationProvider(providerBuilder =>
    {
        builder.Configuration.GetSection(PasswordAuthenticationInterceptorOptions.SectionName).Bind(providerBuilder.Options);
    });
```

To discover what your own identity may do, ask for its session — `HasPermission` is available directly on the
contract:

```c#
var response = await accessClient.Sessions.GetSelfAsync(cancellationToken);

if (response is { IsSuccessStatusCode: true, Content: not null } &&
    response.Content.HasPermission(tenantId, AccessPermissions.Identities.Register))
{
    await accessClient.Identities.PostAsync(registerIdentity, cancellationToken);
}
```

Every `IAccessClient` endpoint is available and each is authorized against the permissions assigned to *your*
identity.  Omitting an authentication provider (`UseBearerAuthenticationProvider()`,
`UseClientCredentialsAuthenticationProvider()` or `UsePasswordAuthenticationProvider()`) fails the host at startup
rather than on the first outbound call.

`UseBearerAuthenticationProvider()` invokes `GetBearerAuthenticationContextAsync` for each request, which may be slow when
the token comes from elsewhere.  Return when the token expires, and it is reused until `RenewToleranceTimeSpan` before
then:

```c#
var credential = new DefaultAzureCredential();

builder.Services
    .AddAccessClient(options =>
    {
        options.BaseAddress = "https://access.example.com";
    })
    .UseBearerAuthenticationProvider(options =>
    {
        options.GetBearerAuthenticationContextAsync = async (_, _) =>
        {
            var token = await credential.GetTokenAsync(new(["https://management.azure.com/.default"]), CancellationToken.None);

            return new(token.Token, token.ExpiresOn);
        };
    });
```

Leave the expiry out when the token depends on the request, since a reused token is sent with every request.

When the [authorization server](#authorization-server) is enabled, an application can authenticate as a registered
confidential client with the `client_credentials` grant instead of an identity name and password; the token is cached
and renewed before it expires:

```c#
builder.Services
    .AddAccessClient(options =>
    {
        options.BaseAddress = "https://access.example.com";
    })
    .UseClientCredentialsAuthenticationProvider(options =>
    {
        builder.Configuration.GetSection(ClientCredentialsAuthenticationInterceptorOptions.SectionName).Bind(options);
    });
```

### Console applications

`Shuttle.Access.RestClient` depends on nothing but the web API contracts and needs no incoming request, so a console
application uses exactly the registration above.  `AddAccessAuthorization()` plays no part — there is no caller to
authorize.

### The two are independent

| | Securing your endpoints | Calling Shuttle.Access as yourself |
| --- | --- | --- |
| Package | `Shuttle.Access.AspNetCore` | `Shuttle.Access.RestClient` |
| Credential | the caller's, forwarded as-is | your application's own |
| Endpoint(s) | `GET /v1/sessions/self` | the whole `IAccessClient` |
| Authorized against | the caller's permissions | your application's permissions |
| Entry point | `ISessionContext` (populated for you) | `IAccessClient` |
| Needs an HTTP request | yes | no |
| Needs an authentication provider | no | **yes** |

Neither package references the other, and a web API that does both simply registers both.  Adding an identity of your
own never changes how callers are authorized, because the caller's session is always resolved from the forwarded
header.

## Applying requirements

Minimal API endpoints use `RequirePermission`, `RequireSession` or `RequireSystemPermission`:

```c#
app.MapGet("/v1/customers", () =>
    {
        // Requires a specific permission.
    })
    .RequirePermission("crm://customers/view");

app.MapGet("/v1/customers/{id:guid}", (Guid id) =>
    {
        // No specific permission, but an active session has to exist.
    })
    .RequireSession();

app.MapPost("/v1/customers/", () =>
    {
        // Requires a specific permission, checked against the system tenant regardless of the caller's active tenant.
    })
    .RequireSystemPermission("crm://customers/register");
```

MVC controllers use the equivalent attributes:

```c#
[HttpGet]
[RequirePermission("crm://customers/view")]
public IEnumerable<Customer> Get()
{
}

[HttpGet("{id:guid}")]
[RequireSession]
public Customer Get(Guid id)
{
}

[HttpPost]
[RequireSystemPermission("crm://customers/register")]
public void Post(Customer customer)
{
}
```

When more than one permission is sufficient, `RequireAnyPermission` and `RequireAnySystemPermission` accept any one of them,
and are available as attributes too.  Requirements may be chained, in which case every one of them has to be satisfied:

```c#
app.MapPost("/v1/customers/{id:guid}/notes", (Guid id) =>
    {
        // Requires `view`, and either `register` or `manage`.
    })
    .RequirePermission("crm://customers/view")
    .RequireAnyPermission("crm://notes/register", "crm://notes/manage");
```

A request with no session yields `401 Unauthorized`; a session without the required permission yields `403 Forbidden`.
`RequireSystemPermission` is intended for entities that are not owned by any one tenant — such as Shuttle.Access's own
identities and tenants — where an operation should only be performed by a caller who holds the given permission in the
system tenant, regardless of which tenant is currently active or which permissions they hold there.

In Shuttle.Access itself, every endpoint that requires a `register` permission to add an entity also accepts the `manage`
permission of that entity.  The exception is a session, where `access://sessions/register` permits a trusted application to
register one for another identity, which `access://sessions/manage` does not.

In Shuttle.Access itself, a role belongs to a tenant, so renaming or removing it, and changing its permissions, is only
possible while that tenant, or the system tenant, is active.  An identity may belong to any number of tenants, so changing
it requires the permission in the system tenant; only its roles can be changed in the tenant to which they belong.  Reading
follows the same boundary: outside the system tenant only the roles, and the identities that have been added to the active
tenant, are returned, and an identity does not show its other tenants or the roles that it has there.  Likewise, only the
active tenant itself is returned, along with the sessions of its identities and the permissions that they have in it.

To check a permission on the *caller* in code, inject `ISessionContext` — it is populated during authentication and
carries the resolved session and tenant.  `HasAnyPermission` accepts any one of the given
permissions:

```c#
app.MapGet("/v1/categories", (ISessionContext sessionContext) =>
{
    if (!sessionContext.HasPermission("pim://categories/review"))
    {
        return Results.Forbid();
    }

    return Results.Ok();
});
```

## Permission structure

Permissions are assigned to roles, and roles to identities, per tenant:

```
.
├─ Permissions
│  ├─ *
│  ├─ system://context/read
│  └─ system://context/write
├─ Roles
│  ├─ Administrator
│  │  └─ Permissions
│  │     └─ *
│  ├─ Reader
│  │  └─ Permissions
│  │     └─ system://context/read
│  └─ Owner
│     └─ Permissions
│        ├─ system://context/read
│        └─ system://context/write
└─ Identity
   ├─ admin
   │  └─ Roles
   │     └─ Administrator
   ├─ someone@domain.com
   │  └─ Roles
   │     └─ Reader
   └─ mrresistor@example.co.za
      └─ Roles
         └─ Owner
```

## Identities

An identity has one primary `Name` plus any number of alternate names. Alternate names let an identity keep its
history and permissions while being known by more than one value — a sign-in name changed at an OAuth provider, or a
legacy name retained after a rename.

| Endpoint | Purpose |
| --- | --- |
| `POST /v1/identities/{id}/alternate-names` | Adds an alternate name |
| `DELETE /v1/identities/{id}/alternate-names/{name}` | Removes an alternate name |
| `PATCH /v1/identities/{id}/alternate-names/promotion` | Promotes an alternate name to be the primary name |

All three are authorized against `AccessPermissions.Identities.Manage`, as is every other change to an identity.
`AccessPermissions.Identities.Register` only permits registering a new identity, which `Manage` permits as well.

Signing in, and any identity search by `Name` or `NameMatch`, matches the primary name *or* any alternate name — once
added, an alternate name can be used to sign in immediately.

`PATCH .../alternate-names/promotion` takes a `Mode`:

| Mode | Effect |
| --- | --- |
| `1` — `Replace` | The alternate becomes the primary name; the previous primary name is discarded and can no longer be used to sign in. |
| `2` — `Swap` | The alternate becomes the primary name; the previous primary name becomes an alternate. |

A session records both names separately: `IdentityName` is always the identity's *current* primary name, while
`SignInName` is whatever name was actually presented when the session was registered — which may be an alternate
name, and may since have diverged from `IdentityName` if the identity was renamed or promoted.

### Sign-in methods

Each identity carries the ways in which it may sign in, as `IdentitySignInMethods` flags:

| Flag | Value | Sign-in |
| --- | --- | --- |
| `Password` | `1` | Identity name and password (`/signin`, `POST /v1/sessions`), with the authenticator as a second factor |
| `OAuth` | `2` | An upstream Shuttle.OAuth provider (`/signin/external/{provider}`, the `/v1/oauth` endpoints) |
| `OpenId` | `4` | A bearer JWT from one of the configured `Issuers` |

- An identity registered without any flags, as well as one registered before the flags existed, allows `OAuth` and
  `OpenId` (`6`, `Identity.DefaultSignInMethods`) but **not** `Password`: password sign-in always has to be allowed
  explicitly.  A registration that includes a password therefore has to include `Password` in its flags, and existing
  identities that still sign in with a password have to be given it before deploying.  The system administrator is
  registered with all of them (`7`); an existing system administrator is given `Password` once, at start-up, if its
  methods are still the legacy default (it is left as it is once its methods have been set, so removing `Password`
  from it is not undone).  An identity registered by an OAuth sign-in allows `OAuth` only.  At least one method is
  required.
- A sign-in by a method the identity does not allow fails in the same way as a wrong password, so that the response
  does not show which methods an identity allows.  The check reads the identity's event stream, so it applies at once
  whatever the consistency mode; for a bearer JWT it is made on every request.
- Removing `Password` also removes the identity's authenticator and clears its password (`AuthenticatorRemoved`,
  `PasswordRemoved`).  Without `Password` an identity cannot register an authenticator, have a password set or reset,
  or receive a password reset token: MFA for the other methods is applied by the provider (see `RequireMultiFactor`).
- Removing a method, or unlinking an external login, deletes the identity's sessions, since they may have been
  established through it.

| Endpoint | Purpose |
| --- | --- |
| `PATCH /v1/identities/{id}/sign-in-methods` | `{ SignInMethods }` sets the flags |
| `DELETE /v1/identities/{id}/external-logins?method=&provider=&subject=` | Unlinks an external login |

Both are authorized against `AccessPermissions.Identities.Manage`.  `POST /v1/identities` accepts an optional
`SignInMethods` (a `Password` is refused when the flags do not include `Password`), and `POST /v1/identities/search`
accepts `SignInMethod` (identities that allow every given flag) and `ShouldIncludeExternalLogins`.

### External logins

An account at an upstream provider is linked to an identity by the provider's stable subject identifier (the
`IdentityExternalLogin` read model, unique per method, provider and subject), rather than by the name the provider
reports:

- A linked account signs in as its identity whatever name the provider reports, e.g. after a rename at the provider.
- An account that is not linked is matched by name only when the provider *links by name*
  (`Api:OAuthSignIn:{provider}:LinkByName`, `Issuers[]:LinkByName`, both `true` by default so that existing
  deployments behave as before); it is then linked on that first sign-in.  Set `LinkByName` to `false` for a provider
  that does not verify the name it reports (e.g. an unverified email address): an account is then used only by the
  identity it was registered or linked with, and an identity that already has the name may not sign in through it.
- An identity has at most one linked account per provider: another account at the provider that reports the same name
  is refused.
- The subject of an OAuth provider is read from its user data (`Api:OAuthSignIn:{provider}:SubjectPropertyName`, e.g.
  `id` for GitHub); without one the account is matched by name only.  The subject of a JWT is its `SubjectClaimType`
  claim (`sub`).

## Password hashing

Passwords are hashed with PBKDF2-HMAC-SHA512 using a random 16-byte salt per hash (`IHashingService.HashPassword`/`VerifyPassword`).  The hash is
self-describing, so it is stored in the existing `PasswordHash` event and message properties without a new event
version.  Hashes created before this scheme (unsalted SHA-256) are still accepted and are replaced by a new hash on the
identity's next successful sign-in, as are hashes created with fewer than `PasswordHashIterations` iterations.

Password sign-in is refused for an identity that has not been activated, and an identity name is locked out after
`SignInMaxFailedAttempts` consecutive failures.  Lockout state lives in `IDistributedCache`: the in-memory default only
locks out per instance, so register a shared cache (SQL Server, Redis) when the web API is scaled out.

Generated passwords are never persisted: `GeneratedPassword` on the `RegisterIdentity`/`IdentityRegistered` messages,
the `Registered` event and the `Identity` contract is obsolete and ignored, and the read-model column has been dropped.
Older `Registered` events in the event store may still contain a plaintext generated password; identities registered
that way should have their password reset.

## Multi-factor authentication

A password sign-in can require a second factor: a code from an authenticator app (TOTP, RFC 6238: HMAC-SHA1, 6 digits,
30-second time steps), or one of the identity's single-use recovery codes.  Sign-ins through an upstream OAuth provider
are left to that provider's own MFA, so only an identity that allows the `Password` [sign-in method](#sign-in-methods)
may register an authenticator (`Available` on `GET /v1/identities/self/authenticator`).  An issuer of bearer JWTs can
be required to have applied MFA with `RequireMultiFactor`.

- Multi-factor authentication is optional per identity: an identity registers an authenticator for itself in the
  Portal (profile drawer → *Authenticator*) or through the API below, never during a sign-in.  Registration is
  confirmed with a first code and returns `Mfa:RecoveryCodeCount` recovery codes, which are shown only once.
- Only an identity with a registered authenticator is asked for a code; every other identity signs in with its password
  alone.  The interactive sign-in asks for the code on `/signin` itself once the password has been verified; the legacy
  `POST /v1/sessions` returns `Result` `SecondFactorRequired` until the request carries the code in `OneTimeCode` (with
  the password).
- A code is accepted once only (its time step is recorded in the identity's event stream), within
  `Mfa:TimeStepTolerance` time steps of the server's clock.  Wrong codes count towards the same lockout as wrong
  passwords.
- The `amr` claim of the ID token is `pwd`, `otp` and `mfa` after an authenticator code, and `pwd` and `mfa` after a
  recovery code.
- The shared secret is encrypted with the Data Protection key ring (`AuthorizationServer:DataProtection`) before it is
  stored in the `AuthenticatorRegistered` event; recovery codes are stored as SHA-256 hashes.  Losing the key ring makes
  every authenticator unusable (recovery codes still work), so persist and protect it as described under
  [Production deployment](#production-deployment).
- The read model only records `AuthenticatorRegisteredAt` (also on the `Identity` contract).

| Endpoint | Purpose |
| --- | --- |
| `GET /v1/identities/self/authenticator` | `RegisteredAt` and `RecoveryCodesRemaining` of the caller's authenticator |
| `POST /v1/identities/self/authenticator/setup` | A new secret: `Secret`, `Uri` (`otpauth://`), `QrCodeSvg` and a `SetupToken` valid for 10 minutes |
| `POST /v1/identities/self/authenticator` | `{ SetupToken, Code }` registers the authenticator and returns the recovery codes |
| `POST /v1/identities/self/authenticator/recovery-codes` | `{ Code }` replaces the recovery codes |
| `DELETE /v1/identities/self/authenticator` | `{ Code }` removes the caller's authenticator |
| `DELETE /v1/identities/{id}/authenticator` | Removes an identity's authenticator (`access://identities/manage`), e.g. when its device and recovery codes are lost |

The self-service endpoints need a session and, except for `GET`, are rate limited with the sign-in policy; changing or
removing a registered authenticator needs a current code (or a recovery code).

## Clients

A client is an OAuth2 / OpenID Connect client: a relying party such as the Portal, or a service that calls an API as
itself.  Clients are event-sourced (`Client` aggregate, `Shuttle.Access.Events.Client.v1`) and projected into
`access.Client`.  They are not tenant-owned, so every endpoint requires a system permission (`AccessPermissions.Clients.*`).

| Endpoint | Permission | Purpose |
| --- | --- | --- |
| `POST /v1/clients/search` | `access://clients/view` | Searches clients by `Ids`, `ClientIds` or `Match` (part of the client id or display name) |
| `GET /v1/clients/{id}` | `access://clients/view` | Returns a client; the secret itself is never returned, only `HasSecret`, `SecretSetAt` and `SecretExpiresAt` |
| `POST /v1/clients` | `access://clients/register` or `access://clients/manage` | Registers a client; with `GenerateSecret` the secret is returned once in the response |
| `PUT /v1/clients/{id}/configuration` | `access://clients/manage` | Replaces the display name, identity, grant types, scopes and JSON Web Key Set |
| `POST /v1/clients/{id}/redirect-uris` | `access://clients/manage` | Adds a redirect URI (`{ "uri": "..." }`); `409 Conflict` when the client already has it |
| `DELETE /v1/clients/{id}/redirect-uris?uri=...` | `access://clients/manage` | Removes a redirect URI; `404 Not Found` when the client does not have it |
| `POST /v1/clients/{id}/post-logout-redirect-uris` | `access://clients/manage` | Adds a post-logout redirect URI |
| `DELETE /v1/clients/{id}/post-logout-redirect-uris?uri=...` | `access://clients/manage` | Removes a post-logout redirect URI |
| `POST /v1/clients/{id}/secret` | `access://clients/manage` | Generates a new secret for a confidential client, returned once |
| `PATCH /v1/clients/{id}/status` | `access://clients/manage` | `1` activates, `2` deactivates |
| `DELETE /v1/clients/{id}` | `access://clients/manage` | Removes the client; its client id can then be registered again |

The client id, client type (`1` public, `2` confidential) and application type (`1` web, `2` native) are fixed at
registration.  A client is active as soon as it is registered: completeness is not a precondition, so a client that
lacks what a request needs (a grant type, a redirect URI or a credential) is simply refused by that request.  Redirect
URIs are added and removed one at a time, after registration.  These rules apply:

- Redirect and post-logout redirect URIs are absolute, without a fragment, user information or wildcard.  Web clients
  use `https`; native clients use `https`, a private-use scheme or an `http` loopback IP address (RFC 8252).  Any `http`
  URI is accepted only while `ClientRegistration:AllowHttpRedirectUris` is set, which is refused in production.
- Grant types are `authorization_code`, `refresh_token` (needs `authorization_code`) and
  `client_credentials` (needs an identity, whose roles give the client its permissions).
- A public client cannot have a secret, a JSON Web Key Set or the `client_credentials` grant type.
- Secrets are generated by the web API, hashed with `IHashingService.HashPassword` and only the hash is sent and stored.

Requests are checked against these rules before they are dispatched and are refused with `400 Bad Request`, since a rule
broken while a message is processed asynchronously would otherwise go unreported.  `ClientRegistration:SeedClients` are
registered, with their redirect URIs, when the application is configured, if their client id is not yet registered.

## Tenant access grants

A tenant access grant gives people who belong to the system tenant, e.g. support, access to the data of one tenant in one
application, for a specific ticket and for a limited time.  Shuttle.Access keeps the grants, decides on access and keeps the
access log.  The application holds the data, so it has to [ask for a decision](#deciding-on-access) before each access.

An application registers the areas to which access can be given as scopes, e.g. `broadsheet://employees`, each time that it
starts.  The part before `://` is the application, and it belongs to the identity that registers it first.  No other
identity can register scopes for it, or do anything with its grants.

| Endpoint | Permission | Purpose |
| --- | --- | --- |
| `POST /v1/tenant-access-scopes` | `delegate` | Registers the scopes of an application |
| `POST /v1/tenant-access-grants` | `delegate` | Someone who belongs to the tenant gives access |
| `POST /v1/tenant-access-grants/request` | `delegate` | Someone in the system tenant requests access |
| `POST /v1/tenant-access-grants/{id}/approve` | `delegate` | Approves what was requested, or less |
| `POST /v1/tenant-access-grants/{id}/decline` | `delegate` | Declines a request |
| `POST /v1/tenant-access-grants/{id}/revoke` | `delegate` or `manage` | Ends access; without an `IdentityId` the session has to have `manage` |
| `POST /v1/tenant-access-grants/emergency` | `delegate` | Requests access that cannot wait for the tenant |
| `POST /v1/tenant-access-grants/{id}/activate` | `delegate` | The requester starts an emergency without approval, for `UnapprovedDurationHours` |
| `POST /v1/tenant-access-grants/{id}/review` | `delegate` | Reviews an emergency that has ended |
| `POST /v1/tenant-access-grants/{id}/review-alert` | `delegate` | Records that the alert for an overdue review has been sent |
| `POST /v1/tenant-access-grants/{id}/release-notification` | `delegate` | The tenant may be told about an emergency from now on |
| `POST /v1/tenant-access-grants/search`, `GET /v1/tenant-access-grants/{id}` | `view` or `delegate` | Returns grants; with only `delegate`, those of the application itself |

The permissions are `access://tenant-access-grants/view`, `/manage` and `/delegate`, and always apply to the system tenant.
An application calls the endpoints as itself, with `IAccessClient.TenantAccess`, and states for whom it is acting in
`IdentityId`.  Shuttle.Access then checks that:

- whoever gives, approves or declines access belongs to the tenant and **not** to the system tenant;
- whoever requests access, or decides on an emergency, belongs to the system tenant;
- an emergency is not approved by its requester, nor reviewed by its requester or approver, or by anyone who has used the
  access according to the access log.

Someone belongs to a tenant when they have been added to it or have a role in it.  Whether that person is an
*administrator* of the tenant is for the application to check: Shuttle.Access trusts it for that, so `delegate` should only
be given to the identity of an application.

Refusals are `403 Forbidden`, invalid values `400 Bad Request` and changes that the state of the grant does not allow
`409 Conflict`.  A grant of another application is `404 Not Found`.

Emergency access that the tenant may not be told about, and the details of a review, are left out unless
`ShouldIncludeInternal` is set.  It may not be set for anything that is shown to the tenant.

Changes are always written directly by the web API, whatever the [consistency](#consistency) mode, so that the caller knows
whether they succeeded.  With eventual consistency a search may still return the previous state.  `TenantAccessRequested`,
`TenantAccessGranted`, `TenantAccessDeclined`, `TenantAccessRevoked`, `TenantAccessReviewed` and
`TenantAccessNotificationReleased` are published; when `IsVisibleToTenant` is `false` the tenant may not be told.
An application can [subscribe](#subscribing-to-events) to them.

### Deciding on access

| Endpoint | Permission | Purpose |
| --- | --- | --- |
| `POST /v1/tenant-access/authorize` | `delegate` | Decides on access, and adds the decision to the access log |
| `POST /v1/tenant-access/{logId}/records` | `delegate` | Adds the identifiers of the records that were returned or changed |
| `POST /v1/tenant-access-log/search` | `view` or `delegate` | Returns the access log; with only `delegate`, that of the application itself |

```csharp
var response = await accessClient.TenantAccess.AuthorizeAsync(new()
{
    IdentityId = identityId, // the person, not the application
    TenantId = tenantId,
    Application = "broadsheet",
    Scope = "broadsheet://employees",
    Access = 1, // read
    Operation = "POST /employees/search",
    FilterNames = ["Name"]
});

// also refused when Shuttle.Access is not available
if (response is not { IsSuccessful: true, Content.IsAllowed: true })
{
    // refuse the request
}
```

A denial is a successful response with `IsAllowed` set to `false`.  Access is allowed when the person belongs to the system
tenant and there is an active grant for the tenant and the scope, which has to allow writing when `Access` is `2`.  What the
tenant has given is used before an emergency.  A decision should not be cached, since revoking a grant would then only take
effect later.

- The search for a grant uses the read model, but the events of the grant decide.  A projection that failed or is behind can
  therefore not extend access, though it can delay a new grant.
- `IsGrantRequired = false` only logs the access, for data that the application does not regard as that of the tenant.
- `IsLogOnly = true` allows what would have been denied and logs it as `AllowedWithoutGrant`, to introduce grants gradually.
- `Access = 3` is for what is never available, whatever has been granted.
- There is no decision when the log cannot be written.

The log has no endpoint to change or delete an entry, and the records can only be added to it once.  It is shown to the
tenant, so it contains the names of filters and the identifiers of records, but never their values, names or content.
Entries for an emergency that the tenant may not be told about are left out unless `ShouldIncludeInternal` is set.  Entries
are not removed automatically.

### Requiring grants in a web API

`Shuttle.Access.TenantAccess` asks for the decision, logs the records and refuses the request, so that a web API only has to
declare its endpoints.  It needs both `AddAccessAuthorization()`, for the session of the caller, and `AddAccessClient()`,
with an identity of the application that has the `delegate` permission.

```csharp
services
    .AddTenantAccess(options =>
    {
        options.Application = "sample";
        options.Scopes = [new() { Name = "sample://employees", Description = "Employees", IsWriteAvailable = true }];

        configuration.GetSection("Sample:TenantAccess").Bind(options); // e.g. the `Mode`
    })
    .UseEmergencyAccess<SampleTenantAccessAlertService>(); // optional

app.MapPost("/employees/search", PostSearch)
    .WithTags("Employees")
    .RequireTenantAccess("sample://employees", TenantAccessType.Read);

static async Task<IResult> PostSearch(ITenantAccessResolver tenantAccessResolver, IEmployeeQuery employeeQuery, Employee.Specification specification, CancellationToken cancellationToken)
{
    // the tenant of the session, or the requested one when the session is in the system tenant and has access
    var tenantId = await tenantAccessResolver.ResolveTenantIdAsync(specification.TenantId, cancellationToken);

    return Results.Ok(await employeeQuery.SearchAsync(tenantId, specification, cancellationToken));
}
```

Use `ResolveTenantIdAsync` for a tenant that is requested, and `CanAccessAsync` for the tenant of a record that was found by
its identifier.  **An endpoint that calls neither is not protected, whatever it declares**, so each application needs tests
that its endpoints really are refused.

| Declaration | Meaning for another tenant |
| --- | --- |
| `RequireTenantAccess(scope, access)` | A grant is required.  `TenantAccessType.Prohibited` is never available |
| `LogTenantAccess(access, getTenantIdsAsync)` | No grant is required, but the access is logged.  `getTenantIdsAsync` is for an endpoint that does not call the resolver |
| `ExemptFromTenantAccess()` | Neither restricted nor logged; for the grants and the access log themselves |
| *(none)* | Prohibited, when the endpoint calls the resolver |

- Only sessions in the system tenant (`AccessOptions.SystemTenantId`) are affected.  Anyone else always gets the tenant of
  the session, without a call to Shuttle.Access.
- The decision is made and logged before any data is read, once for each tenant and request, and is not kept for the next.
- The identifiers of the records are logged before the response is sent.  When that fails nothing is returned, though a
  change may have been made.
- A missing grant is `403 Forbidden`, and `503 Service Unavailable` when Shuttle.Access gives no decision.
  `CanAccessAsync` returns `false` for a missing grant instead.
- The names of the filters are those properties of an argument of a type named `Specification`, or derived from one, that
  differ from their defaults.
- The operation is logged as `Employees.Search`: the first tag, and the name of the handler without `Post`.  `Put` becomes
  `Update`.

The scopes are registered in the background when the application starts, every 30 seconds until it succeeds.

| Option | Default | Description |
| --- | --- | --- |
| `Application` | *(required)* | The part of the scopes before `://` |
| `Scopes` | *(required)* | The areas to which access can be given |
| `Mode` | `Enforced` | `LogOnly` allows access without a grant and logs it as `AllowedWithoutGrant`, **including what is prohibited** |
| `MessageTypes` | *(none)* | The [messages](#subscribing-to-events) to subscribe to, e.g. `Shuttle.Access.Messages.v1.TenantAccessRevoked`.  These need an inbox, so `AddTenantAccess` has to be called after `AddHopper` |
| `IgnoredFilterNames` | *(none)* | Filters that are not logged, in addition to `TenantId`, `MaximumRows` and `PageNumber` |
| `RecordIdPropertyNames` | `Id`, `EventId` | Where the identifier of a returned record is found; the first property that exists is used |
| `RecordTenantIdPropertyNames` | `OwnerTenantId`, `TenantId` | Where the tenant of a returned record is found |

`UseGrantPolicy<T>()` decides, with an `ITenantAccessGrantPolicy`, whether a grant is required for a tenant and scope;
otherwise it always is.  `UseResolver<T>()` replaces the `ITenantAccessResolver`, for an application with further rules.

`UseEmergencyAccess<T>()` adds `ITenantAccessEmergencyService`, which requests, approves and starts emergency access.  It
calls your `ITenantAccessAlertService` first, and nothing happens when that throws, so that no emergency starts unnoticed.
The same service is called, once, when a review is overdue; this is checked every hour.  Everything else, e.g. giving,
revoking and reviewing access, is available from `ITenantAccessClient`.  Its `ApproveAsync` and `ActivateAsync` do not send
an alert, so these should not be used for an emergency.

### Upgrading

The new projection first has to catch up with the existing events when an existing deployment is upgraded.  Missing
permissions are registered when the web API starts and every projection is up to date.  Until then it is attempted again
every 5 seconds in the background, while the web API already handles requests, so the new permissions may only be available
some time after the first start.  This needs something that processes the projections: the web API itself
(`Shuttle:Recall:EventProcessing:AutoStart`, which is `true` in its `appsettings.json`) or `Shuttle.Access.Server`.

## Subscribing to events

An application can have events of Shuttle.Access sent to its own inbox without access to the database of Shuttle.Access.  It
registers its inbox with the web API, so its own subscription store remains available for its own events.

```csharp
var response = await accessClient.Subscriptions.RegisterAsync(new()
{
    InboxWorkTransportUri = "rabbitmq://./broadsheet-work",
    MessageTypes = [typeof(TenantAccessRevoked).FullName!] // from `Shuttle.Access.Messages`
});
```

| Endpoint | Permission | Purpose |
| --- | --- | --- |
| `POST /v1/subscriptions` | `register` or `manage` | Adds subscriptions; may be repeated, e.g. each time that the application starts |
| `POST /v1/subscriptions/search` | `view` or `register` | Returns subscriptions; with only `register`, those of the identity itself |
| `DELETE /v1/subscriptions/{id}` | `manage` or `register` | Removes a subscription; with only `register`, one of the identity itself |

The permissions are `access://subscriptions/view`, `/manage` and `/register`, and always apply to the system tenant.

- Only these events are available: `AllSessionsDeleted`, `SessionDeleted`, `SessionRefreshed`, `TenantAccessDeclined`,
  `TenantAccessGranted`, `TenantAccessNotificationReleased`, `TenantAccessRequested`, `TenantAccessReviewed` and
  `TenantAccessRevoked`, all in `Shuttle.Access.Messages.v1`.  An event is sent for every application and tenant, so the
  subscriber has to ignore what is not meant for it.
- Shuttle.Access sends with its own credentials.  The address therefore has to use the scheme and name of a transport that
  is configured for Shuttle.Access, and may not be one of its own queues.  With eventual consistency the server publishes some
  of the events, so it needs the same transports as the web API.
- The inbox has to exist.  That is not checked, so register once the bus of the application has been started.
- An inbox belongs to the identity that registers it first; another identity receives `409 Conflict`.
- Nothing is sent anymore once the identity has been removed.  Withdrawing the permission only prevents new subscriptions, so
  existing ones have to be removed as well.
- Stopping an application does not end its subscriptions: the messages wait in its inbox until they are removed.

Without an outbox, an inbox to which nothing can be sent also stops the subscribers after it, and the processing of the event.
Configure one for the web API, and for the server when it processes the events, so that each message is delivered separately.
One that cannot be delivered is retried immediately, up to `MaximumFailureCount`, and then moved to the error queue:

```json
"Shuttle": {
  "Hopper": {
    "Outbox": {
      "WorkTransportUri": "rabbitmq://./access-webapi-outbox-work",
      "ErrorTransportUri": "rabbitmq://./shuttle-error"
    }
  }
}
```

## Authorization server

With `Shuttle:Access:AuthorizationServer:Enabled` the web API is also an OAuth2 / OpenID Connect authorization server
([OpenIddict](https://documentation.openiddict.com/)).  It serves:

| Endpoint | Purpose |
| --- | --- |
| `GET /.well-known/openid-configuration` | Discovery document |
| `GET /.well-known/jwks` | JSON Web Key Set used to validate the access tokens |
| `GET/POST /connect/authorize` | Authorization endpoint: the authorization code flow, with PKCE required (see `RequirePkceForConfidentialClients`) |
| `POST /connect/token` | Token endpoint: the `authorization_code`, `refresh_token` and `client_credentials` grants |
| `GET/POST /connect/userinfo` | `sub`, plus `name` and `preferred_username` with the `profile` scope |
| `GET/POST /connect/endsession` | Signs out: ends the session and redirects to a registered post-logout redirect URI |
| `POST /connect/introspect` | Token introspection, for confidential clients |
| `POST /connect/revoke` | Token revocation |

Clients are read from `access.ClientApplication`, which the client projection keeps in step with the `Client`
aggregate; only an active client with at least one grant type is allowed anything.  A `client_credentials` token acts as
the client's identity: its session is registered (or renewed) as for any other sign-in, so its permissions are those of
the identity's roles.  Request the `access` scope to obtain a token for Shuttle.Access (audience `shuttle-access`):

``` http
POST /connect/token
Authorization: Basic {base64(client_id:client_secret)}
Content-Type: application/x-www-form-urlencoded

grant_type=client_credentials&scope=access
```

The web API validates its own tokens in-process, so `Authorization: Bearer {access_token}` works on every endpoint
and, unchanged, in every application secured by `Shuttle.Access.AspNetCore`.  Expired and revoked tokens and
authorizations are pruned periodically.

### Interactive sign-in

Users sign in on the issuer's own origin, so neither credentials nor the sign-in cookie are ever handled by a client:

| Page | Purpose |
| --- | --- |
| `/signin` | Identity name and password (while `Api:AllowPasswordAuthentication` is set) and a button per configured `Shuttle:OAuth` provider (`/signin/external/{provider}`, returning to `/signin/callback`); for an identity with an authenticator, the authenticator code (or a recovery code) on the same page once the password has been verified — see [Multi-factor authentication](#multi-factor-authentication) |
| `/consent` | Asks for consent for a client registered with the `Explicit` consent type; the answer is remembered as a permanent authorization |
| `/signout` | Confirms a sign-out requested without an `id_token_hint`, and reports a completed sign-out |

- The pages mimic the Portal's sign-in card and follow the browser's colour-scheme preference (the Portal's dark
  theme, or its light theme when the browser prefers light).  They run no scripts; their stylesheet is embedded in the
  web API and served at `/signin/site.css`.  A provider's button shows its logo from
  `{Api:ExtensionFolder}/OAuth/{SvgFileName or provider name}.svg` when that file exists.
- The sign-in is remembered in the `Shuttle:Access:AuthorizationServer:SignIn:CookieName` cookie (`HttpOnly`,
  `SameSite=Lax`, `Secure` outside development), which expires with `AccessOptions.SessionDuration` (sliding).
- The password sign-in uses the usual checks (lockout after repeated failures, activation) and always reports the same
  error; the pages are rate limited with the sign-in policy and served with a strict content security policy.
- An upstream provider's redirect URI is `{Issuer}signin/callback`, which has to be registered with that provider.
  Unknown identities are registered when `Api:OAuthRegisterUnknownIdentities` is set.
- Each identity holds a single session, and every token and the sign-in cookie carry its id (`sid`).  Deleting the
  session — `DELETE /v1/sessions/{id}`, `DELETE /v1/sessions/self` or signing out through `/connect/endsession` —
  revokes the identity's authorizations and tokens, refuses the next refresh (`invalid_grant`), stops the web API from
  accepting its access tokens and requires a new sign-in: the identity is signed out everywhere.
- A session registered through the authorization server holds a session token per client (its `Application` is the
  client id), so the sessions view shows the clients a session is used by.
- `GET /v1/sessions/self/tenants` returns the caller's active tenants, and `GET /v1/server/configuration` returns the
  `AuthorizationServerIssuer` while the server is enabled.  The Portal uses both to sign in with the authorization code
  flow (client id `VITE_ACCESS_CLIENT_ID`, by default `shuttle-portal`).

#### Shuttle.Portal

The Portal has no sign-in form of its own: these pages are the only sign-in, and the Portal is a client like any
other.

- Its `/sign-in` route redirects to the issuer at once (offering a *Continue to sign in* button only after a failed
  sign-in), and `/signin-callback` completes the authorization code flow.  Signing out ends the session through
  `/connect/endsession`, which signs the identity out everywhere.
- Tokens are held in memory only and sent as `Bearer` to every API, so a reload signs in again silently while the
  issuer's sign-in cookie is valid.
- The authorization server therefore has to be enabled (`Shuttle:Access:AuthorizationServer:Enabled`) for the Portal:
  without an `AuthorizationServerIssuer` in the server configuration it cannot sign in.  The former
  `VITE_ACCESS_USE_AUTHORIZATION_SERVER` setting, the Portal's password form and its `/oauth` callback have been
  removed.
- `POST /v1/sessions` and the `/v1/oauth` endpoints remain for other callers (e.g. `Shuttle.Access.RestClient`).

### Production deployment

Outside development the web API refuses to start unless:

- **Certificates** are configured: at least one signing and one encryption certificate, preferably from Azure Key Vault
  (`KeyVaultUri` + `CertificateName`, authenticated with `DefaultAzureCredential`, e.g. a managed identity with the
  `Key Vault Secrets User` role).  The process, with Bicep and Terraform for the vault, certificates, key, identity and
  roles, is in [Azure Key Vault](https://www.pendel.co.za/shuttle-access/azure-key-vault.html).
- **The Data Protection key ring is shared**: `DataProtection:PersistKeysToDatabase` stores it in
  `access.DataProtectionKey`, protected at rest by `DataProtection:KeyVaultKeyIdentifier` (a Key Vault key, needing
  `Key Vault Crypto User`) or by `DataProtection:Certificate`.  It protects the sign-in cookie and the antiforgery
  tokens, so every instance has to share it.

Behind a TLS-terminating proxy or ingress, list it in `Shuttle:Access:Api:ForwardedHeaders` (`KnownProxies` or
`KnownNetworks`): the server refuses requests that do not arrive over `https`, and the sign-in rate limit is per caller
IP address.  `UseHsts()` is applied outside the `Development` environment.

**Rotating a signing certificate** — OpenIddict signs with the certificate that expires last, so a new one is added
with an `ActivateAt` instead of replacing the old one:

1. Create the new certificate version in Key Vault and add it to `SigningCertificates` with its `Version` pinned and
   `ActivateAt` at least the resource servers' key set cache period (`Local` validation: on an unknown key at once;
   `Microsoft.IdentityModel` default: up to 12 hours; 24 hours is a safe default) plus `AccessTokenLifetime` in the
   future.  Deploy: the key is published in the JSON Web Key Set but does not sign yet.
2. At `ActivateAt` every instance starts signing with it — no deployment is needed.
3. Once `RefreshTokenLifetime` has passed (refresh tokens and authorization codes are signed too), remove the old
   certificate.

Encryption certificates rotate the same way (they are not published, so `ActivateAt` only has to cover a rolling
deployment); keep the old one for `RefreshTokenLifetime` as well, since it decrypts stored refresh tokens.  A full
runbook, and how the server is checked with the OpenID Foundation conformance suite, are in [conformance](conformance/)
and the [Pendel documentation](https://www.pendel.co.za/shuttle-access/authorization-server.html).

## Consistency

Shuttle.Access is event-sourced (`Shuttle.Recall`): every mutation is appended to an event store, and the `Identity`,
`Permission`, `Role`, and `Tenant` read models used to answer queries are projections built from those events.
`Shuttle.Access.WebApi` can process a mutation in one of two ways, selected per-deployment by
`Shuttle:Recall:EventProcessing:ImmediateConsistency:Enabled`:

| | Immediate (`Enabled: true`, the web API's default) | Eventual (`Enabled: false`) |
| --- | --- | --- |
| Where the command runs | in-process, inside the `Shuttle.Access.WebApi` request | on the separate `Shuttle.Access.Server` process |
| How it gets there | dispatched straight to the `Shuttle.Mediator` participant | sent as a Hopper message to the server's inbox queue |
| When projections update | synchronously, before the HTTP response is returned | asynchronously, whenever the server's background event processor gets to it |
| Read-your-writes | guaranteed | **not** guaranteed — a query issued right after a write may still see the old state |
| Requires `Shuttle.Access.Server` to be running | no | yes |

`MessageDispatcher` (`Shuttle.Access.WebApi/MessageDispatcher.cs`) is what switches between the two — every mutating
endpoint calls it with both a Hopper message and the equivalent `Shuttle.Mediator` participant message, and it picks
one based on `RecallOptions.EventProcessing.ImmediateConsistency.Enabled`.

When immediate consistency is enabled, `Shuttle.Access.WebApi` also registers Recall's primitive event sequencer
in-process (`RegisterPrimitiveEventSequencing()`), since it can no longer rely on `Shuttle.Access.Server` to assign
sequence numbers to events it saves itself. `Shuttle.Access.Server` always registers it regardless, because it is the
one process guaranteed to be running whenever eventual consistency is in play.

If a projection handler throws while running immediately, the event is not lost — `Shuttle.Recall` raises
`EventProcessing.ImmediateConsistencyFailed`, and the event is still picked up and retried by the eventual event
processor on `Shuttle.Access.Server`'s next pass. See `Shuttle.Recall`'s
[Immediate Consistency](https://github.com/Shuttle/Shuttle.Recall#immediateconsistency-options) documentation for the
underlying mechanism; this section only covers how Shuttle.Access wires it up.

Prefer immediate consistency for a single-instance/all-in-one deployment, where guaranteeing that a client's next
query reflects its own write is worth doing the projection work on the request thread. Prefer eventual consistency
when scaling `Shuttle.Access.WebApi` out horizontally behind a load balancer — a single `Shuttle.Access.Server`
instance then owns all projection writes instead of every replica racing to apply the same event.

## Configuration

All Shuttle.Access-specific settings live under `Shuttle:Access` in `appsettings.json`. JWT issuer and OAuth provider
configuration are covered on the
[documentation site](https://www.pendel.co.za/shuttle-access/json-web-tokens.html); the tables below cover everything
else. The connection string (`ConnectionStrings:Access`), `Shuttle:Hopper` (queue addresses
and message routes), and `Shuttle:OAuth` follow standard `Shuttle.Hopper`/`Shuttle.OAuth` configuration.

### Transports

`Shuttle.Access.Server` and `Shuttle.Access.WebApi` do not reference any Hopper transport. Transports are loaded when the application starts, using [Shuttle.Plugins](https://github.com/Shuttle/Shuttle.PlugIns), so any transport that supports it may be used without changing Shuttle.Access.

Each transport requires its binaries and a settings file, whose names are case-sensitive on Linux:

| Location | Contents |
| --- | --- |
| `{PLUGINS_FOLDER}/Shuttle.Hopper.{transport}` | The binaries of the transport. The `PLUGINS_FOLDER` environment variable is optional and defaults to the `plugins` folder of the application. |
| `{CONFIGURATION_FOLDER}/Shuttle.Hopper.{transport}.settings.json` | The settings of the transport, next to `appsettings.json`. A transport is only loaded when this file exists, and at least one is required. |

The transport used for a queue is selected by the scheme of its URI, and the URI host selects the child key of `Options`. For example, the following `Shuttle.Hopper.RabbitMQ.settings.json` is used by `rabbitmq://local/{queue}`:

```json
{
  "Options": {
    "local": {
      "Host": "localhost",
      "Username": "shuttle",
      "Password": "shuttle!"
    }
  }
}
```

The URIs are specified in `appsettings.json`:

```json
{
  "Shuttle": {
    "Hopper": {
      "Inbox": {
        "WorkTransportUri": "rabbitmq://local/access-server-inbox-work",
        "DeferredTransportUri": "rabbitmq://local/access-server-inbox-deferred",
        "ErrorTransportUri": "rabbitmq://local/access-error"
      }
    }
  }
}
```

The web API's `MessageRoutes` URI must point at the same transport as the server's work queue.

Any option may be overridden in the `Shuttle:Plugins:Shuttle.Hopper.{transport}:Options` section of the application's configuration, for example using an environment variable:

```text
Shuttle__Plugins__Shuttle.Hopper.RabbitMQ__Options__local__Password
```

The name contains dots, which Docker accepts but the `export` command of `bash` does not.

#### Adding a transport

The Docker images do not contain any transport. Each transport is available as an image that contains only its binaries, such as `shuttle/hopper-transport-azurestoragequeues`; see [Plugins](https://github.com/Shuttle/Shuttle.Hopper/blob/master/README.md#plugins) for all of them. The tag is the version of `Shuttle.Hopper`, and has to have the same major version as that used by Shuttle.Access, which is `24` for Shuttle.Access `13.0.0`.

##### Docker

The [`docker-compose.yml`](.package/docker-compose.yml) file includes the transport. To run the containers individually, copy the transport to a volume, which is used by both the server and the web API:

```powershell
docker run --rm -v access-plugins:/target shuttle/hopper-transport-azurestoragequeues:24.0.0-rc.1
```

Then specify the volume, and the settings file of the transport, for each container:

```powershell
docker run -d --name access-server -e "CONFIGURATION_FOLDER=/configuration" -e "PLUGINS_FOLDER=/plugins" -v "access-plugins:/plugins:ro" -v "{folder}/server-appsettings.json:/configuration/appsettings.json:ro" -v "{folder}/Shuttle.Hopper.AzureStorageQueues.settings.json:/configuration/Shuttle.Hopper.AzureStorageQueues.settings.json:ro" shuttle/access-server:{version}
```

Run the transport image again, and restart the containers, to use another version of the transport.

##### Azure Container Apps

An init container copies the transport to a volume that only exists for the replica, and the settings files are mounted from secrets. The same applies to the web API:

```bicep
template: {
  initContainers: [
    {
      name: 'transport'
      image: transportImage
      volumeMounts: [
        { volumeName: 'plugins', mountPath: '/target' }
      ]
    }
  ]
  containers: [
    {
      name: 'access-server'
      image: accessServerImage
      env: [
        { name: 'CONFIGURATION_FOLDER', value: '/configuration' }
        { name: 'PLUGINS_FOLDER', value: '/plugins' }
      ]
      volumeMounts: [
        { volumeName: 'plugins', mountPath: '/plugins' }
        { volumeName: 'configuration', mountPath: '/configuration' }
      ]
    }
  ]
  volumes: [
    { name: 'plugins', storageType: 'EmptyDir' }
    {
      name: 'configuration'
      storageType: 'Secret'
      secrets: [
        { secretRef: 'appsettings', path: 'appsettings.json' }
        { secretRef: 'transport-settings', path: 'Shuttle.Hopper.AzureStorageQueues.settings.json' }
      ]
    }
  ]
}
```

##### Custom image

The transport may also be included in an image that is based on that of Shuttle.Access, in which case `PLUGINS_FOLDER` is not required:

```dockerfile
FROM shuttle/access-server:{version}

COPY --from=shuttle/hopper-transport-azurestoragequeues:24.0.0-rc.1 /plugins/ /opt/shuttle.access.server/plugins/
```

The folder for the web API is `/opt/shuttle.access.webapi/plugins/`.

##### Other transports

A transport that does not have an image is downloaded using the [`get-plugin.ps1`](.package/get-plugin.ps1) script, which requires PowerShell, the .NET SDK and access to the NuGet sources. The folder that it creates may be mounted, or copied to a custom image:

```powershell
./get-plugin.ps1 -Package {package} -Version {version} -Runtime linux-x64
```

#### Development

The launch profiles, and the integration tests, use the `plugins` folder in the root of the repository, which is not under source control. The `AzureStorageQueues` transport is active by default, so it has to be downloaded before the applications or integration tests are run, and again when its version changes:

```powershell
./.package/get-plugin.ps1 -Package Shuttle.Hopper.AzureStorageQueues -Version 24.0.0-rc.1
```

To use RabbitMQ instead, download `Shuttle.Hopper.RabbitMQ`, rename `Shuttle.Hopper.RabbitMQ.settings.inactive.json` in both projects to `Shuttle.Hopper.RabbitMQ.settings.json`, and use the `rabbitmq` URIs in `appsettings.json` and `appsettings.Development.json`. The `Shuttle.Hopper.AzureStorageQueues.settings.json` files may be renamed in the same way when that transport is not required.

#### Upgrading the transports to 13.0.0

The `Shuttle:Hopper:AzureStorageQueues` and `Shuttle:Hopper:RabbitMQ` sections of `appsettings.json` are no longer used, nor is the connection string with the name of an Azure Storage Queues transport. Move these to the settings file of the transport, and any overrides, such as user secrets, to `Shuttle:Plugins:Shuttle.Hopper.{transport}:Options`. The applications do not start without a settings file.

The Docker images do not contain any transport, so at least one has to be [added](#adding-a-transport).

### `Shuttle:Access` — shared (`Shuttle.Access`)

| Property | Default | Description |
| --- | --- | --- |
| `SystemTenantId` | `c3ee3908-716b-48df-abda-33b49e09be97` | Id of the built-in system tenant |
| `SystemTenantName` | `System` | Name of the built-in system tenant |
| `SystemAdministratorIdentityName` | `shuttle-admin` | Identity name seeded on first run |
| `SystemAdministratorPassword` | `shuttle-admin` | Password seeded on first run — `Shuttle.Access.WebApi` and `Shuttle.Access.Server` refuse to start in the `Production` environment while this is the default (or empty) |
| `SessionDuration` | `08:00:00` | How long a session is valid for once registered |
| `SessionRenewalTolerance` | `00:15:00` | Window before expiry within which a session is renewed rather than re-issued |
| `PasswordHashIterations` | `210000` | PBKDF2-HMAC-SHA512 iterations for new password hashes (minimum `100000`) — see [Password hashing](#password-hashing) |
| `SignInMaxFailedAttempts` | `5` | Consecutive failed password sign-ins after which the identity name is locked out |
| `SignInLockoutDuration` | `00:15:00` | How long an identity name stays locked out |
| `Mfa:Issuer` | `Shuttle Access` | The issuer shown in the authenticator app (no colon) |
| `Mfa:RecoveryCodeCount` | `10` | Recovery codes issued with an authenticator (1–20) |
| `Mfa:TimeStepTolerance` | `1` | 30-second time steps before and after the current one whose codes are accepted (0–2) |
| `TenantAccess:DurationHours` | `[]` (4, 24, 72, 168) | The durations that [access to a tenant](#tenant-access-grants) may be given for |
| `TenantAccess:EmergencyDurationHours` | `[]` (1, 2, 4) | The durations that emergency access may be given for |
| `TenantAccess:UnapprovedDurationHours` | `1` | The duration of an emergency that is started without approval |
| `TenantAccess:RequestValidity` | `7.00:00:00` | How long a request can be approved |
| `TenantAccess:ReviewWorkingDays` | `5` | Working days within which an emergency has to be reviewed once it has ended |
| `ClientRegistration:AllowHttpRedirectUris` | `false` | Accepts `http` redirect URIs for any client — development only; refused in the `Production` environment |
| `ClientRegistration:SeedClients` | `[]` | Clients registered when the application is configured: `ClientId`, `DisplayName`, `ClientType`, `ApplicationType`, `ConsentType`, `RedirectUris`, `PostLogoutRedirectUris`, `GrantTypes`, `Scopes`, `IdentityName` (registered without a password when missing) and `Secret` (development only; refused in the `Production` environment) — see [Clients](#clients) |

### `Shuttle:Access:Api` — `Shuttle.Access.WebApi`

| Property | Default | Description |
| --- | --- | --- |
| `AllowPasswordAuthentication` | `true` | Whether `POST /v1/sessions` accepts an identity name/password body |
| `OAuthRegisterUnknownIdentities` | `true` | Whether a successful OAuth sign-in registers a new identity when none exists |
| `OAuthSignIn:{provider}:LinkByName` | `true` | Whether an account at the provider that is not linked yet is linked to the identity with the name it reports — see [External logins](#external-logins) |
| `OAuthSignIn:{provider}:SubjectPropertyName` | *(empty)* | The property of the provider's user data holding the account's stable identifier (e.g. `id`); required when `LinkByName` is `false` |
| `ExtensionFolder` | `./.extension` | Folder Shuttle.Access.WebApi looks in for OAuth provider SVG icons (`{ExtensionFolder}/OAuth/{provider}.svg`) |
| `AllowedCorsOrigins` | `[]` | Origins allowed to call the web API from a browser (e.g. the Portal), as an array or a comma-separated string.  `*` allows any origin and has to be opted into explicitly.  When empty, any origin is allowed in the `Development` environment only, and **none** otherwise |
| `SignInRateLimitPermitLimit` | `20` | Requests permitted per client IP address per window on the credential endpoints (`POST /v1/sessions`, the OAuth endpoints, password change/reset); excess requests receive `429 Too Many Requests` |
| `SignInRateLimitWindow` | `00:01:00` | Fixed window for `SignInRateLimitPermitLimit` |
| `ForwardedHeaders:KnownProxies` | `[]` | IP addresses of reverse proxies whose `X-Forwarded-For` / `X-Forwarded-Proto` headers are trusted |
| `ForwardedHeaders:KnownNetworks` | `[]` | Networks (CIDR, e.g. `10.0.0.0/23`) of trusted reverse proxies; forwarded headers are only processed when either list is set |

### `Shuttle:Access:Authorization` — `Shuttle.Access.AspNetCore` / `Shuttle.Access.WebApi`

The same section is bound by two different option classes: `Shuttle.Access.AspNetCore`'s `AccessAuthorizationOptions`
(used by every application, including the web API, to secure its own endpoints) and, only within
`Shuttle.Access.WebApi` itself, `AccessAuthenticationOptions` (used because the web API is the one deployment that
validates issuers and tokens). The properties each binds are disjoint, so nothing conflicts.

| Property | Bound by | Default | Description |
| --- | --- | --- | --- |
| `BaseAddress` | every app except `Shuttle.Access.WebApi` | *(empty)* | Address of the `Shuttle.Access.WebApi` deployment that resolves the caller's session |
| `Realm` | every app | `API` | Realm reported on a `401` challenge |
| `TokenValidation` | every app except `Shuttle.Access.WebApi` | `Delegated` | `Local` validates the authorization server's access tokens in-process (see [Validating access tokens locally](#validating-access-tokens-locally)) |
| `Audience` | every app except `Shuttle.Access.WebApi` | `shuttle-access` | Audience a locally validated access token has to carry |
| `RequireHttpsMetadata` | every app except `Shuttle.Access.WebApi` | `true` | Whether the discovery document and key set have to be retrieved over `https` (switch off for local development only) |
| `SessionCacheDuration` | every app except `Shuttle.Access.WebApi` | `00:05:00` | How long a resolved session is cached; evicted earlier on a published session change |
| `RevokedSessionRetention` | every app except `Shuttle.Access.WebApi` | `01:00:00` | How long the tokens of a deleted session keep being refused (at least the access token lifetime) |
| `InsecureModeEnabled` | `Shuttle.Access.WebApi` only | `false` | Logs the header and payload (never the signature) of received JWTs for diagnostics; it does **not** bypass validation.  Never enable in production, since payloads may contain personal data |
| `Issuers` | `Shuttle.Access.WebApi` only | `[]` | Accepted JWT issuers — see [JSON Web Tokens](https://www.pendel.co.za/shuttle-access/json-web-tokens.html) |

Each entry in `Issuers` additionally accepts:

| Property | Default | Description |
| --- | --- | --- |
| `RequireAudience` | `true` | At least one entry in `Audiences` is required, so that a token the issuer minted for another application is never accepted.  Startup fails for an issuer without `Audiences` unless this is explicitly `false` |
| `JwksRefreshMinimumInterval` | `00:05:00` | A token signed with a key missing from the cached key set (e.g. after the issuer rotated its keys) triggers a re-fetch of `JwksUri`, at most once per this interval |
| `SubjectClaimType` | `sub` | The claim holding the stable identifier by which the token's subject is linked to an identity |
| `LinkByName` | `true` | Whether a subject that is not linked yet is linked to the identity named by `IdentityNameClaimTypes` — see [External logins](#external-logins) |
| `RequireMultiFactor` | `false` | Accept a token only when its `amr` claim holds one of `MultiFactorAmrValues`, i.e. the issuer applied MFA |
| `MultiFactorAmrValues` | `["mfa", "otp", "hwk", "swk", "fpt"]` | The `amr` values (RFC 8176) that show multi-factor authentication |

### `Shuttle:Access:AuthorizationServer` — `Shuttle.Access.WebApi`

| Property | Default | Description |
| --- | --- | --- |
| `Enabled` | `false` | Enables the [authorization server](#authorization-server) |
| `Issuer` | *(empty)* | Absolute issuer URI (e.g. `https://access.example.com/`); `https` unless `Development:AllowHttp` |
| `AccessTokenLifetime` | `00:10:00` | Lifetime of issued access tokens; at most one hour outside development |
| `AuthorizationCodeLifetime` | `00:01:00` | Lifetime of authorization codes |
| `IdentityTokenLifetime` | `00:10:00` | Lifetime of identity tokens |
| `RefreshTokenLifetime` | `14.00:00:00` | Lifetime of refresh tokens, which are rotated on every use |
| `RefreshTokenReuseLeeway` | `00:00:30` | How long a redeemed refresh token may be redeemed again (e.g. by concurrent requests) |
| `UseReferenceRefreshTokens` | `true` | Stores refresh tokens and hands out only a reference, so that they can be revoked |
| `SignIn:CookieName` | `__Host-shuttle-access` | Name of the sign-in cookie; the `__Host-` prefix is dropped while `Development:AllowHttp` is set |
| `SigningCertificates` | `[]` | Certificates that sign tokens; all are published in the JSON Web Key Set and the active one that expires last signs |
| `EncryptionCertificates` | `[]` | Certificates that encrypt tokens other than access tokens (which are signed JWTs); the active one that expires last encrypts, all decrypt |
| `RequirePkceForConfidentialClients` | `true` | Requires PKCE of confidential clients as well (public clients always); switch off only for a client that cannot send a code challenge, such as the conformance suite |
| `PruneInterval` | `01:00:00` | How often expired and revoked tokens and authorizations are pruned; `00:00:00` disables pruning |
| `PruneAfter` | `14.00:00:00` | Minimum age of a token or authorization before it is pruned |

Each certificate comes from exactly one of:

- Azure Key Vault: `KeyVaultUri`, `CertificateName` and optionally `Version` (the latest when empty; pin it for signing
  certificates, since a renewal would otherwise sign at the next start before it has been published);
- a PKCS#12 file: `Path`, `Password`;
- a certificate store: `Thumbprint`, with `StoreName` = `My` and `StoreLocation` = `CurrentUser` by default.

`ActivateAt` (optional) delays the use of a certificate for signing or encrypting until then, for rotation.  At least
one active signing and one active encryption certificate is required unless a development key option below is used.

`DataProtection` (the ASP.NET Core Data Protection key ring of the sign-in cookie and antiforgery tokens):

| Property | Default | Description |
| --- | --- | --- |
| `ApplicationName` | `Shuttle.Access` | Isolates the key ring; the same on every instance |
| `PersistKeysToDatabase` | `false` | Stores the key ring in `access.DataProtectionKey`; required outside development |
| `KeyVaultKeyIdentifier` | *(empty)* | Azure Key Vault key (e.g. `https://kv.vault.azure.net/keys/access-data-protection`) that wraps the keys at rest |
| `Certificate` | *(none)* | Certificate (as above) that encrypts the keys at rest, instead of `KeyVaultKeyIdentifier` |
| `PreviousCertificates` | `[]` | Replaced certificates that still decrypt existing keys |

Outside development exactly one of `KeyVaultKeyIdentifier` and `Certificate` is required.

`Development` (refused in production, and each setting needs `Development:Enabled`):

| Property | Default | Description |
| --- | --- | --- |
| `Enabled` | `false` | Allows the development settings below |
| `AllowHttp` | `false` | Allows an `http` issuer and requests over `http` |
| `UseDevelopmentCertificates` | `false` | Uses OpenIddict's self-signed development certificates (persisted in the user's certificate store) |
| `UseEphemeralKeys` | `false` | Uses in-memory keys, so tokens do not survive a restart (tests) |

### `Shuttle:Access:Server` — `Shuttle.Access.Server`

| Property | Default | Description |
| --- | --- | --- |
| `MonitorKeepAliveInterval` | `00:00:15` | Interval at which the server's keep-alive heartbeat runs |
| `Timeout` | `00:02:00` | Keep-alive timeout before the server is considered unresponsive |

### `Shuttle:Access:SqlServer` — `Shuttle.Access.SqlServer`

| Property | Default | Description |
| --- | --- | --- |
| `ConnectionString` | *(empty)* | Overrides `ConnectionStrings:Access` when set |
| `CommandTimeout` | `00:00:30` | SQL command timeout |
| `OAuthGrantLifetime` | `00:10:00` | How long an upstream OAuth grant (state + PKCE verifier) stored in `access.OAuthGrant` may be redeemed; each grant is redeemable once |

### `Shuttle:Access:Client` — `Shuttle.Access.RestClient`

| Property | Default | Description |
| --- | --- | --- |
| `BaseAddress` | *(empty)* | Address of the `Shuttle.Access.WebApi` deployment to call |
| `RenewToleranceTimeSpan` | `00:05:00` | Window before the session or token expires within which the client renews it |

#### `Shuttle:Access:Client:PasswordAuthenticationInterceptor`

| Property | Default | Description |
| --- | --- | --- |
| `IdentityName` | *(empty)* | Identity used to authenticate this application as itself |
| `Password` | *(empty)* | Password for `IdentityName` |
| `TenantId` | *(none)* | Tenant to authenticate against, if not the system tenant |

#### `Shuttle:Access:Client:ClientCredentialsAuthenticationInterceptor`

| Property | Default | Description |
| --- | --- | --- |
| `ClientId` | *(empty)* | Client id of a confidential client with the `client_credentials` grant type |
| `ClientSecret` | *(empty)* | Secret of the client |
| `Scope` | `access` | Scope(s) requested, separated by spaces |
| `TenantId` | *(none)* | Tenant to authenticate against, if not the system tenant |
| `TokenEndpoint` | *(empty)* | Token endpoint; read from `{BaseAddress}/.well-known/openid-configuration` when empty |

### `Shuttle:Recall:EventProcessing:ImmediateConsistency` — consistency toggle

| Property | Default in `Shuttle.Access.WebApi` | Default in `Shuttle.Access.Server` | Description |
| --- | --- | --- | --- |
| `Enabled` | `true` | `false` | Selects immediate vs. eventual consistency — see [Consistency](#consistency) above |

### `Shuttle:Recall:SqlServer:Storage` — event store keys

| Property | Default | Description |
| --- | --- | --- |
| `IdKeySecret` | *(empty)* | Secret of at least 32 characters, required by both `Shuttle.Access.WebApi` and `Shuttle.Access.Server` |

The unique keys of identities, roles, permissions, tenants, and clients (e.g. an identity name, which may be an e-mail
address) are stored in `access.IdKey` as hashes that are created using `IdKeySecret`:

- `Shuttle.Access.WebApi` and `Shuttle.Access.Server` have to use the same value.  An application fails on startup when
  there is no secret, or when it differs from the one first used with the database.
- Keep the secret outside of `appsettings.json` and the database: use the `Shuttle__Recall__SqlServer__Storage__IdKeySecret`
  environment variable (e.g. from a key vault), or user secrets for development.  The value in `.package` is only
  intended for the demo containers.
- Keep a safe copy.  The keys cannot be recovered from the hashes, so the secret cannot be changed once it is in use.

**Upgrading an existing database** — `Shuttle.Recall` versions prior to 25.0.0 stored the keys as plain text, and the
applications do not start until these have been hashed:

1. Back up the database, and stop the web API and the server.
2. If `.scripts/rekey-roles.sql` is still required, run it now since it cannot be used once the keys have been hashed.
3. Set the `SHUTTLE_RECALL_ID_KEY_SECRET` environment variable to the value that will be used for `IdKeySecret`.
4. Run the `Shuttle.Recall.SqlServer.Storage.Database` console application from the `Shuttle.Recall` repository:

```bash
Shuttle.Recall.SqlServer.Storage.Database --connection-string "connection-string" --schema "access" --upgrade-id-keys
```

The `IdKey` table no longer contains the actual keys once they have been hashed, and they cannot be recovered from the hashes.  If the keys are still required, add the `--backup` argument to copy them to the `[access].[IdKeyPlainText]` table before they are replaced:

```bash
Shuttle.Recall.SqlServer.Storage.Database --connection-string "connection-string" --schema "access" --upgrade-id-keys --backup
```

The upgrade fails when the table already exists.  No backup is made by default, since it keeps the plain text keys, which may contain personal data, in the database; remove the table when it is no longer required.

The upgrade cannot be reversed.  Configure `IdKeySecret` for both applications before starting the new versions.

# Documentation

Please visit the [Shuttle.Access documentation](https://www.pendel.co.za/shuttle-access/home.html) for more information.
