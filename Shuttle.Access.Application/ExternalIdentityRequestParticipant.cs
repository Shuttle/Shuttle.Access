using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Shuttle.Contract;
using Shuttle.Mediator;
using Shuttle.Recall;
using Shuttle.Recall.SqlServer.Storage;

namespace Shuttle.Access.Application;

/// <summary>
///     Reads the identity from its event stream (as the password sign-in does) rather than from the projection, so that
///     a change to the identity's sign-in methods or links applies at once, whatever the consistency mode.
/// </summary>
public class ExternalIdentityRequestParticipant(IEventStore eventStore, IIdKeyRepository idKeyRepository, ILogger<ExternalIdentityRequestParticipant>? logger = null, TimeProvider? timeProvider = null)
    : IParticipant<ExternalIdentityRequest>
{
    private readonly IEventStore _eventStore = Guard.AgainstNull(eventStore);
    private readonly IIdKeyRepository _idKeyRepository = Guard.AgainstNull(idKeyRepository);
    private readonly ILogger<ExternalIdentityRequestParticipant> _logger = logger ?? NullLogger<ExternalIdentityRequestParticipant>.Instance;
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task HandleAsync(ExternalIdentityRequest message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        var externalLogin = message.HasSubject ? new IdentityExternalLogin(message.Method, message.Provider, message.Subject) : null;
        var linkedId = externalLogin == null ? null : await _idKeyRepository.FindAsync(externalLogin.Key(), cancellationToken);
        var namedId = linkedId.HasValue ? null : await _idKeyRepository.FindAsync(Identity.Key(message.Name), cancellationToken);

        if (!linkedId.HasValue)
        {
            if (!namedId.HasValue)
            {
                // neither linked nor known by name: the caller may register the identity (with the link)
                return;
            }

            if (!message.LinkByName)
            {
                // the name belongs to an identity that this account has not been linked to, and the provider is not
                // trusted to prove the name
                message.Forbidden();
                return;
            }
        }

        var id = linkedId ?? namedId!.Value;
        var stream = await _eventStore.GetAsync(id, cancellationToken: cancellationToken);
        var identity = new Identity();

        stream.Apply(identity);

        if (stream.IsEmpty || identity.Removed || !identity.AllowsSignInMethod(message.Method))
        {
            message.Forbidden();
            return;
        }

        if (externalLogin != null && !linkedId.HasValue)
        {
            if (identity.HasOtherExternalLogin(message.Method, message.Provider, message.Subject))
            {
                // another account at the provider is linked already, and reports the same name
                message.Forbidden();
                return;
            }

            if (!identity.HasExternalLogin(message.Method, message.Provider, message.Subject))
            {
                stream.Add(identity.LinkExternalLogin(message.Method, message.Provider, message.Subject, _timeProvider.GetUtcNow()));
            }

            await _idKeyRepository.AddAsync(id, externalLogin.Key(), cancellationToken);
            await _eventStore.SaveAsync(stream, cancellationToken);

            _logger.LogInformation("[ExternalLoginLinked] : method = '{Method}' / provider = '{Provider}' / identity = '{IdentityName}'", message.Method, message.Provider, identity.Name);
        }

        message.Resolved(identity.Name);
    }
}
