using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shuttle.Contract;
using Shuttle.Recall;
using Shuttle.Recall.SqlServer.Storage;

namespace Shuttle.Access.SqlServer;

public class AuthenticationService(IOptions<AccessOptions> accessOptions, IEventStore eventStore, IIdKeyRepository idKeyRepository, IHashingService hashingService, ISignInLockout signInLockout, ITotpService totpService, IAuthenticatorSecretProtector authenticatorSecretProtector, ILogger<AuthenticationService>? logger = null)
    : IAuthenticationService
{
    private readonly AccessOptions _accessOptions = Guard.AgainstNull(Guard.AgainstNull(accessOptions).Value);
    private readonly IAuthenticatorSecretProtector _authenticatorSecretProtector = Guard.AgainstNull(authenticatorSecretProtector);
    private readonly IEventStore _eventStore = Guard.AgainstNull(eventStore);
    private readonly IHashingService _hashingService = Guard.AgainstNull(hashingService);
    private readonly IIdKeyRepository _idKeyRepository = Guard.AgainstNull(idKeyRepository);
    private readonly ILogger<AuthenticationService> _logger = logger ?? NullLogger<AuthenticationService>.Instance;
    private readonly ISignInLockout _signInLockout = Guard.AgainstNull(signInLockout);
    private readonly ITotpService _totpService = Guard.AgainstNull(totpService);

    public async Task<AuthenticationResult> AuthenticateAsync(string identityName, string password, string oneTimeCode, CancellationToken cancellationToken = default)
    {
        Guard.AgainstEmpty(identityName);

        if (await IsLockedOutAsync(identityName, cancellationToken))
        {
            return AuthenticationResult.Failure;
        }

        var (stream, identity) = await LoadAsync(identityName, cancellationToken);

        if (stream == null || identity == null)
        {
            // counted as well, so that probing for unknown names is throttled in the same way as guessing passwords
            await _signInLockout.RegisterFailureAsync(identityName, cancellationToken);
            await _accessOptions.AuthenticationUnknownIdentity.InvokeAsync(new(identityName), cancellationToken);

            return AuthenticationResult.Failure;
        }

        var verification = identity.VerifyPassword(_hashingService, password);

        // an identity that may not sign in with a password fails in the same way as a wrong password, so that the
        // response does not show which methods the identity allows
        if (verification == PasswordVerificationResult.Failed || !identity.Activated || identity.Removed || !identity.AllowsSignInMethod(IdentitySignInMethods.Password))
        {
            return await FailAsync(identityName, cancellationToken);
        }

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            stream.Add(identity.SetPassword(_hashingService.HashPassword(password)));
        }

        var result = AuthenticationResult.Success;

        if (identity.HasAuthenticator)
        {
            if (string.IsNullOrWhiteSpace(oneTimeCode))
            {
                // neither a failure nor a success: the lockout is reset only once the second factor has been verified
                await SaveRehashAsync(stream, identity, cancellationToken);

                return AuthenticationResult.SecondFactorRequired;
            }

            result = UseSecondFactor(stream, identity, oneTimeCode);

            if (!result.Authenticated)
            {
                return await FailAsync(identityName, cancellationToken);
            }
        }

        return await SucceedAsync(stream, identity, result, cancellationToken);
    }

    public async Task<AuthenticationResult> VerifySecondFactorAsync(string identityName, string oneTimeCode, CancellationToken cancellationToken = default)
    {
        Guard.AgainstEmpty(identityName);

        if (await IsLockedOutAsync(identityName, cancellationToken))
        {
            return AuthenticationResult.Failure;
        }

        var (stream, identity) = await LoadAsync(identityName, cancellationToken);

        if (stream == null || identity == null || !identity.Activated || identity.Removed || !identity.HasAuthenticator || !identity.AllowsSignInMethod(IdentitySignInMethods.Password))
        {
            return await FailAsync(identityName, cancellationToken);
        }

        var result = UseSecondFactor(stream, identity, oneTimeCode);

        return result.Authenticated
            ? await SucceedAsync(stream, identity, result, cancellationToken)
            : await FailAsync(identityName, cancellationToken);
    }

    private async Task<AuthenticationResult> FailAsync(string identityName, CancellationToken cancellationToken)
    {
        await _signInLockout.RegisterFailureAsync(identityName, cancellationToken);
        await _accessOptions.AuthenticationFailed.InvokeAsync(new(identityName), cancellationToken);

        return AuthenticationResult.Failure;
    }

    private async Task<bool> IsLockedOutAsync(string identityName, CancellationToken cancellationToken)
    {
        if (!await _signInLockout.IsLockedOutAsync(identityName, cancellationToken))
        {
            return false;
        }

        LogMessage.SignInLockedOut(_logger, identityName);

        await _accessOptions.AuthenticationFailed.InvokeAsync(new(identityName), cancellationToken);

        return true;
    }

    private async Task<(EventStream? Stream, Identity? Identity)> LoadAsync(string identityName, CancellationToken cancellationToken)
    {
        var id = await _idKeyRepository.FindAsync(Identity.Key(identityName), cancellationToken);

        if (!id.HasValue)
        {
            return (null, null);
        }

        var identity = new Identity();
        var stream = await _eventStore.GetAsync(id.Value, cancellationToken: cancellationToken);

        stream.Apply(identity);

        return (stream, identity);
    }

    private async Task SaveRehashAsync(EventStream stream, Identity identity, CancellationToken cancellationToken)
    {
        if (!stream.ShouldSave())
        {
            return;
        }

        try
        {
            await _eventStore.SaveAsync(stream, cancellationToken);

            LogMessage.PasswordRehashed(_logger, identity.Name);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // the password has been verified; the hash is upgraded on a later sign-in instead
            LogMessage.PasswordRehashFailed(_logger, identity.Name, ex.Message);
        }
    }

    private async Task<AuthenticationResult> SucceedAsync(EventStream stream, Identity identity, AuthenticationResult result, CancellationToken cancellationToken)
    {
        if (result.SecondFactor != SecondFactorType.None)
        {
            try
            {
                // records the use of the code; a concurrent sign-in with the same code fails on the stream's version
                await _eventStore.SaveAsync(stream, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogMessage.SecondFactorNotRecorded(_logger, identity.Name, ex.Message);

                return await FailAsync(identity.Name, cancellationToken);
            }
        }
        else
        {
            await SaveRehashAsync(stream, identity, cancellationToken);
        }

        await _signInLockout.ResetAsync(identity.Name, cancellationToken);
        await _accessOptions.Authenticated.InvokeAsync(new(identity.Name), cancellationToken);

        return result;
    }

    private AuthenticationResult UseSecondFactor(EventStream stream, Identity identity, string oneTimeCode)
    {
        var code = new string((oneTimeCode ?? string.Empty).Where(char.IsAsciiLetterOrDigit).ToArray()).ToUpperInvariant();

        if (code.Length == TotpService.Digits)
        {
            byte[] secret;

            try
            {
                secret = _authenticatorSecretProtector.Unprotect(identity.AuthenticatorProtectedSecret);
            }
            catch (Exception ex)
            {
                // e.g. the Data Protection key ring has been lost; recovery codes still work
                LogMessage.AuthenticatorSecretUnavailable(_logger, identity.Name, ex.Message);

                return AuthenticationResult.Failure;
            }

            var timeStep = _totpService.Verify(secret, code, identity.LastAuthenticatorTimeStep);

            if (!timeStep.HasValue)
            {
                return AuthenticationResult.Failure;
            }

            stream.Add(identity.UseAuthenticator(timeStep.Value));

            return AuthenticationResult.SuccessWithAuthenticator;
        }

        var recoveryCodeHash = RecoveryCodes.Hash(_hashingService, code);

        if (code.Length != RecoveryCodes.Length || !identity.HasRecoveryCode(recoveryCodeHash))
        {
            return AuthenticationResult.Failure;
        }

        stream.Add(identity.UseRecoveryCode(recoveryCodeHash));

        return AuthenticationResult.SuccessWithRecoveryCode;
    }
}
