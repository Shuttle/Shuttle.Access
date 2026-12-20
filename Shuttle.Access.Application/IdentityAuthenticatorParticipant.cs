using Shuttle.Contract;
using Shuttle.Mediator;
using Shuttle.Recall;

namespace Shuttle.Access.Application;

/// <summary>
///     Changes an identity's authenticator.  Like a password change, these are written to the identity's event stream
///     directly, whatever the consistency mode: the secret is already encrypted and never travels on the bus.
/// </summary>
public class IdentityAuthenticatorParticipant(IEventStore eventStore, TimeProvider? timeProvider = null) :
    IParticipant<RegisterIdentityAuthenticator>,
    IParticipant<RemoveIdentityAuthenticator>,
    IParticipant<RegisterIdentityRecoveryCodes>,
    IParticipant<GetIdentityAuthenticator>
{
    private readonly IEventStore _eventStore = Guard.AgainstNull(eventStore);
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task HandleAsync(RegisterIdentityAuthenticator message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        var (stream, identity) = await LoadAsync(message.IdentityId, cancellationToken);

        stream.Add(identity.RegisterAuthenticator(message.ProtectedSecret, message.RecoveryCodeHashes, _timeProvider.GetUtcNow()));

        if (message.VerifiedTimeStep > 0)
        {
            stream.Add(identity.UseAuthenticator(message.VerifiedTimeStep));
        }

        await _eventStore.SaveAsync(stream, builder => builder.Audit(message), cancellationToken);
    }

    public async Task HandleAsync(GetIdentityAuthenticator message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        var (_, identity) = await LoadAsync(message.IdentityId, cancellationToken);

        message.Assign(identity.AuthenticatorRegisteredAt, identity.RecoveryCodesRemaining, identity.AllowsSignInMethod(IdentitySignInMethods.Password));
    }

    public async Task HandleAsync(RegisterIdentityRecoveryCodes message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        var (stream, identity) = await LoadAsync(message.IdentityId, cancellationToken);

        stream.Add(identity.RegisterRecoveryCodes(message.RecoveryCodeHashes));

        await _eventStore.SaveAsync(stream, builder => builder.Audit(message), cancellationToken);
    }

    public async Task HandleAsync(RemoveIdentityAuthenticator message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        var (stream, identity) = await LoadAsync(message.IdentityId, cancellationToken);

        if (!identity.HasAuthenticator)
        {
            return;
        }

        stream.Add(identity.RemoveAuthenticator(_timeProvider.GetUtcNow()));

        await _eventStore.SaveAsync(stream, builder => builder.Audit(message), cancellationToken);

        message.MarkRemoved();
    }

    private async Task<(EventStream Stream, Identity Identity)> LoadAsync(Guid identityId, CancellationToken cancellationToken)
    {
        var stream = await _eventStore.GetAsync(identityId, cancellationToken: cancellationToken);

        if (stream.IsEmpty)
        {
            throw new ApplicationException(string.Format(Access.Resources.IdentityNotFoundException, identityId));
        }

        var identity = new Identity();

        stream.Apply(identity);

        return identity.Removed
            ? throw new ApplicationException(string.Format(Access.Resources.IdentityNotFoundException, identityId))
            : (stream, identity);
    }
}
