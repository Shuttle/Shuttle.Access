using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shuttle.Contract;
using Shuttle.Recall;
using Shuttle.Recall.SqlServer.Storage;

namespace Shuttle.Access.SqlServer;

public class AuthenticationService(IOptions<AccessOptions> accessOptions, IEventStore eventStore, IIdKeyRepository idKeyRepository, IHashingService hashingService, ISignInLockout signInLockout, ILogger<AuthenticationService>? logger = null)
    : IAuthenticationService
{
    private readonly AccessOptions _accessOptions = Guard.AgainstNull(Guard.AgainstNull(accessOptions).Value);
    private readonly IEventStore _eventStore = Guard.AgainstNull(eventStore);
    private readonly IHashingService _hashingService = Guard.AgainstNull(hashingService);
    private readonly IIdKeyRepository _idKeyRepository = Guard.AgainstNull(idKeyRepository);
    private readonly ILogger<AuthenticationService> _logger = logger ?? NullLogger<AuthenticationService>.Instance;
    private readonly ISignInLockout _signInLockout = Guard.AgainstNull(signInLockout);

    public async Task<AuthenticationResult> AuthenticateAsync(string identityName, string password, CancellationToken cancellationToken = default)
    {
        Guard.AgainstEmpty(identityName);

        if (await _signInLockout.IsLockedOutAsync(identityName, cancellationToken))
        {
            LogMessage.SignInLockedOut(_logger, identityName);

            await _accessOptions.AuthenticationFailed.InvokeAsync(new(identityName), cancellationToken);

            return AuthenticationResult.Failure;
        }

        var id = await _idKeyRepository.FindAsync(Identity.Key(identityName), cancellationToken);

        if (!id.HasValue)
        {
            // counted as well, so that probing for unknown names is throttled in the same way as guessing passwords
            await _signInLockout.RegisterFailureAsync(identityName, cancellationToken);
            await _accessOptions.AuthenticationUnknownIdentity.InvokeAsync(new(identityName), cancellationToken);

            return AuthenticationResult.Failure;
        }

        var identity = new Identity();
        var stream = await _eventStore.GetAsync(id.Value, cancellationToken: cancellationToken);

        stream.Apply(identity);

        var verification = identity.VerifyPassword(_hashingService, password);

        if (verification == PasswordVerificationResult.Failed || !identity.Activated || identity.Removed)
        {
            await _signInLockout.RegisterFailureAsync(identityName, cancellationToken);
            await _accessOptions.AuthenticationFailed.InvokeAsync(new(identityName), cancellationToken);

            return AuthenticationResult.Failure;
        }

        await _signInLockout.ResetAsync(identityName, cancellationToken);

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            await RehashAsync(stream, identity, password, cancellationToken);
        }

        await _accessOptions.Authenticated.InvokeAsync(new(identityName), cancellationToken);

        return AuthenticationResult.Success;
    }

    private async Task RehashAsync(EventStream stream, Identity identity, string password, CancellationToken cancellationToken)
    {
        try
        {
            stream.Add(identity.SetPassword(_hashingService.HashPassword(password)));

            await _eventStore.SaveAsync(stream, cancellationToken);

            LogMessage.PasswordRehashed(_logger, identity.Name);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // the sign-in has already succeeded; the hash is upgraded on a later sign-in instead
            LogMessage.PasswordRehashFailed(_logger, identity.Name, ex.Message);
        }
    }
}
