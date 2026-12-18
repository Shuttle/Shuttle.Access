using System.Transactions;
using Shuttle.Access.Messages.v1;
using Shuttle.Contract;
using Shuttle.Hopper;
using Session = Shuttle.Access.Query.Session;

namespace Shuttle.Access.WebApi;

public class SessionTerminationService(IBus bus, ISessionQuery sessionQuery, ISessionCache sessionCache, IAuthorizationRevocationService authorizationRevocationService) : ISessionTerminationService
{
    public async Task<bool> TerminateAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        Session? session;
        var removed = false;

        using (var tx = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled))
        {
            var specification = new Session.Specification().AddId(sessionId);

            session = (await Guard.AgainstNull(sessionQuery).SearchAsync(specification, cancellationToken)).FirstOrDefault();

            if (session != null && await sessionQuery.RemoveAsync(specification, cancellationToken) > 0)
            {
                Guard.AgainstNull(sessionCache).Flush(session.IdentityId);

                await Guard.AgainstNull(bus).PublishAsync(new SessionDeleted
                {
                    Id = session.Id,
                    IdentityId = session.IdentityId,
                    IdentityName = session.IdentityName
                }, cancellationToken);

                removed = true;
            }

            tx.Complete();
        }

        if (session != null)
        {
            // outside the transaction scope, since the authorization store uses its own connection; a session that
            // is already gone is still revoked, in case an earlier revocation failed
            await Guard.AgainstNull(authorizationRevocationService).RevokeAsync(session.IdentityId, cancellationToken);
        }

        return removed;
    }
}
