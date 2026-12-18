# OpenID Connect conformance

Production readiness of the authorization server is established by running the
[OpenID Foundation conformance suite](https://openid.net/certification/about-conformance-suite/) against a **staging**
deployment (never production: the conformance clients need `RequirePkceForConfidentialClients` switched off and seeded
secrets, which production refuses).  The hosted suite at <https://www.certification.openid.net/> is used, so the
staging issuer has to be reachable from the internet over `https`.

## Test plans

| Test plan | Variants | Covers |
| --- | --- | --- |
| *OpenID Connect Core: Basic Certification Profile Authorization server test* (`oidcc-basic-certification-test-plan`) | `server_metadata=discovery`, `client_registration=static_client`, `client_auth_type=client_secret_basic` (and again with `client_secret_post`) | Authorization code flow, `prompt`, `max_age`, `id_token_hint`, code reuse, refresh tokens, userinfo |
| *OpenID Connect Core: Config Certification Profile Authorization server test* (`oidcc-config-certification-test-plan`) | — | Discovery document and JSON Web Key Set |
| *OpenID Connect RP-Initiated Logout* (`oidcc-rp-initiated-logout-certification-test-plan`) | `client_registration=static_client`, `response_type=code` | `/connect/endsession` with and without `id_token_hint`, `state`, invalid post-logout redirect URIs |

## Preparing staging

1. Deploy the web API as for production: Key Vault certificates, the shared Data Protection key ring and forwarded
   headers (see the
   [authorization server documentation](https://www.pendel.co.za/shuttle-access/authorization-server.html)).
2. Add [`appsettings.Conformance.json`](appsettings.Conformance.json) to the staging configuration.  It switches
   `RequirePkceForConfidentialClients` off (the suite does not send a code challenge; public clients still have to)
   and seeds the two confidential clients the suite uses, with the suite's redirect URIs for the alias
   `shuttle-access`.
3. Supply the client secrets outside the file (at least 32 random characters each), e.g. as environment variables or
   Key Vault references:

   ``` text
   Shuttle__Access__ClientRegistration__SeedClients__0__Secret
   Shuttle__Access__ClientRegistration__SeedClients__1__Secret
   ```

   Seeded secrets are refused in the `Production` environment, so staging has to run with another environment name
   (e.g. `Staging`).
4. Register an identity with a password for the interactive sign-ins the suite asks for, and make sure
   `Shuttle:Access:Api:AllowPasswordAuthentication` is set on staging.

## Running

1. Sign in to <https://www.certification.openid.net/> and create each test plan above.
2. Paste [`oidcc-configuration.json`](oidcc-configuration.json) as the plan's JSON configuration, with the staging
   discovery URL and the two client secrets.
3. Run every test module.  Tests that need a sign-in show the authorization URL: open it, sign in with the test
   identity, and, where the module asks for it, take a screenshot of the error page (e.g. an invalid redirect URI must
   not redirect).
4. Every module has to finish as *passed*; *warning* and *review* results are recorded with an explanation in the
   release notes.  Export the results (*Download all logs*) and keep them with the release.

Once done, remove `appsettings.Conformance.json` and the two clients (or delete them in the Portal).
