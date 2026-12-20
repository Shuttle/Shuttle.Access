using Asp.Versioning;
using Asp.Versioning.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Shuttle.Access.Application;
using Shuttle.Access.AspNetCore;
using Shuttle.Access.WebApi.Contracts.v1;
using Shuttle.Mediator;

namespace Shuttle.Access.WebApi;

/// <summary>
///     The signed-in identity's authenticator app (multi-factor authentication), and its reset by an administrator.
/// </summary>
public static class AuthenticatorEndpoints
{
    private static async Task<IResult> Delete([FromBody] AuthenticatorCode message, ISessionContext sessionContext, IAuthenticationService authenticationService, IMediator mediator)
    {
        if (!sessionContext.IsAuthorized)
        {
            return Results.Unauthorized();
        }

        // the session alone is not enough: removing the second factor needs the second factor
        if (!(await authenticationService.VerifySecondFactorAsync(sessionContext.Session.IdentityName, message.Code)).Authenticated)
        {
            return Results.BadRequest();
        }

        await mediator.SendAsync(new RemoveIdentityAuthenticator(sessionContext.Session.IdentityId, sessionContext.TenantId, sessionContext.Session.IdentityName));

        return Results.Ok();
    }

    private static async Task<IResult> DeleteIdentity(Guid id, ISessionContext sessionContext, IMediator mediator)
    {
        var message = new RemoveIdentityAuthenticator(id, sessionContext.TenantId, sessionContext.Session.IdentityName);

        await mediator.SendAsync(message);

        return message.Removed ? Results.Ok() : Results.NotFound();
    }

    private static async Task<IResult> Get(ISessionContext sessionContext, IMediator mediator)
    {
        if (!sessionContext.IsAuthorized)
        {
            return Results.Unauthorized();
        }

        var message = new GetIdentityAuthenticator(sessionContext.Session.IdentityId);

        await mediator.SendAsync(message);

        return Results.Ok(new Authenticator
        {
            RegisteredAt = message.RegisteredAt,
            RecoveryCodesRemaining = message.RecoveryCodesRemaining,
            Available = message.PasswordSignInAllowed
        });
    }

    public static WebApplication MapAuthenticatorEndpoints(this WebApplication app, ApiVersionSet versionSet)
    {
        var apiVersion1 = new ApiVersion(1, 0);

        app.MapGet("/v{version:apiVersion}/identities/self/authenticator", Get)
            .WithTags("Authenticators")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSession();

        app.MapPost("/v{version:apiVersion}/identities/self/authenticator/setup", PostSetup)
            .RequireRateLimiting(RateLimiting.SignInPolicyName)
            .WithTags("Authenticators")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSession();

        app.MapPost("/v{version:apiVersion}/identities/self/authenticator", Post)
            .RequireRateLimiting(RateLimiting.SignInPolicyName)
            .WithTags("Authenticators")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSession();

        app.MapDelete("/v{version:apiVersion}/identities/self/authenticator", Delete)
            .RequireRateLimiting(RateLimiting.SignInPolicyName)
            .WithTags("Authenticators")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSession();

        app.MapPost("/v{version:apiVersion}/identities/self/authenticator/recovery-codes", PostRecoveryCodes)
            .RequireRateLimiting(RateLimiting.SignInPolicyName)
            .WithTags("Authenticators")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequireSession();

        app.MapDelete("/v{version:apiVersion}/identities/{id:Guid}/authenticator", DeleteIdentity)
            .WithTags("Authenticators")
            .WithApiVersionSet(versionSet)
            .MapToApiVersion(apiVersion1)
            .RequirePermission(AccessPermissions.Identities.Register);

        return app;
    }

    private static async Task<IResult> Post([FromBody] RegisterAuthenticator message, ISessionContext sessionContext, IAuthenticatorEnrolmentService authenticatorEnrolmentService, IAuthenticatorSecretProtector authenticatorSecretProtector, IHashingService hashingService, IOptions<AccessOptions> accessOptions, IMediator mediator)
    {
        if (!sessionContext.IsAuthorized)
        {
            return Results.Unauthorized();
        }

        var registration = await RegisterAsync(message.SetupToken, message.Code, sessionContext.Session.IdentityId, sessionContext.Session.IdentityName, sessionContext.TenantId, authenticatorEnrolmentService, authenticatorSecretProtector, hashingService, accessOptions.Value, mediator);

        return registration.Result switch
        {
            AuthenticatorRegistrationResult.Registered => Results.Ok(new Contracts.v1.RecoveryCodes { Codes = registration.RecoveryCodes }),
            AuthenticatorRegistrationResult.AlreadyRegistered => Results.Conflict(),
            _ => Results.BadRequest()
        };
    }

    private static async Task<IResult> PostRecoveryCodes([FromBody] AuthenticatorCode message, ISessionContext sessionContext, IAuthenticationService authenticationService, IHashingService hashingService, IOptions<AccessOptions> accessOptions, IMediator mediator)
    {
        if (!sessionContext.IsAuthorized)
        {
            return Results.Unauthorized();
        }

        if (!(await authenticationService.VerifySecondFactorAsync(sessionContext.Session.IdentityName, message.Code)).Authenticated)
        {
            return Results.BadRequest();
        }

        var (codes, hashes) = Access.RecoveryCodes.Generate(hashingService, accessOptions.Value.Mfa.RecoveryCodeCount);

        await mediator.SendAsync(new RegisterIdentityRecoveryCodes(sessionContext.Session.IdentityId, hashes, sessionContext.TenantId, sessionContext.Session.IdentityName));

        return Results.Ok(new Contracts.v1.RecoveryCodes { Codes = codes });
    }

    private static async Task<IResult> PostSetup(ISessionContext sessionContext, IAuthenticatorEnrolmentService authenticatorEnrolmentService, IMediator mediator)
    {
        if (!sessionContext.IsAuthorized)
        {
            return Results.Unauthorized();
        }

        var message = new GetIdentityAuthenticator(sessionContext.Session.IdentityId);

        await mediator.SendAsync(message);

        if (!message.PasswordSignInAllowed)
        {
            return Results.BadRequest(string.Format(Access.Resources.PasswordSignInNotAllowedException, sessionContext.Session.IdentityName));
        }

        return message.RegisteredAt.HasValue
            ? Results.Conflict()
            : Results.Ok(authenticatorEnrolmentService.Begin(sessionContext.Session.IdentityName));
    }

    /// <summary>
    ///     Registers the authenticator of a completed setup; shared by the endpoint and the sign-in enrolment page.
    /// </summary>
    internal static async Task<(AuthenticatorRegistrationResult Result, List<string> RecoveryCodes)> RegisterAsync(string setupToken, string code, Guid identityId, string identityName, Guid auditTenantId, IAuthenticatorEnrolmentService authenticatorEnrolmentService, IAuthenticatorSecretProtector authenticatorSecretProtector, IHashingService hashingService, AccessOptions accessOptions, IMediator mediator)
    {
        var completed = authenticatorEnrolmentService.Complete(setupToken, identityName, code);

        if (!completed.HasValue)
        {
            return (AuthenticatorRegistrationResult.InvalidCode, []);
        }

        var existing = new GetIdentityAuthenticator(identityId);

        await mediator.SendAsync(existing);

        if (!existing.PasswordSignInAllowed)
        {
            return (AuthenticatorRegistrationResult.NotAllowed, []);
        }

        if (existing.RegisteredAt.HasValue)
        {
            return (AuthenticatorRegistrationResult.AlreadyRegistered, []);
        }

        var (codes, hashes) = Access.RecoveryCodes.Generate(hashingService, accessOptions.Mfa.RecoveryCodeCount);

        await mediator.SendAsync(new RegisterIdentityAuthenticator(identityId, authenticatorSecretProtector.Protect(completed.Value.Secret), hashes, completed.Value.TimeStep, auditTenantId, identityName));

        return (AuthenticatorRegistrationResult.Registered, codes);
    }
}

public enum AuthenticatorRegistrationResult
{
    InvalidCode = 0,
    AlreadyRegistered = 1,
    Registered = 2,

    /// <summary>
    ///     The identity may not sign in with a password, of which the authenticator is the second factor.
    /// </summary>
    NotAllowed = 3
}
