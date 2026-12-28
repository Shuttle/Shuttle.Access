using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Shuttle.Access.Events.Client.v1;
using Shuttle.Access.Messages.v1;
using Shuttle.Access.SqlServer;
using Shuttle.Contract;
using Shuttle.Hopper;
using Shuttle.Recall;

namespace Shuttle.Access.EventProcessing.v1.EventHandlers;

/// <summary>
///     Projects the <see cref="Client" /> aggregate into `access.Client` and into the authorization server's (OpenIddict)
///     application, `access.ClientApplication`.  The secret hash is projected so that the authorization server can
///     verify client secrets; it is never returned by the client query.
/// </summary>
public class ClientHandler(ILogger<ClientHandler> logger, AccessDbContext accessDbContext, IBus bus)
    :
        IEventHandler<Registered>,
        IEventHandler<DisplayNameSet>,
        IEventHandler<IdentitySet>,
        IEventHandler<RedirectUriAdded>,
        IEventHandler<RedirectUriRemoved>,
        IEventHandler<PostLogoutRedirectUriAdded>,
        IEventHandler<PostLogoutRedirectUriRemoved>,
        IEventHandler<GrantTypeAdded>,
        IEventHandler<GrantTypeRemoved>,
        IEventHandler<ScopeAdded>,
        IEventHandler<ScopeRemoved>,
        IEventHandler<SecretSet>,
        IEventHandler<JsonWebKeySetSet>,
        IEventHandler<Activated>,
        IEventHandler<Deactivated>,
        IEventHandler<Removed>
{
    public async Task HandleAsync(IEventHandlerContext<Activated> context, CancellationToken cancellationToken = default)
    {
        await SetStatusAsync(Guard.AgainstNull(context).PrimitiveEvent.Id, ClientStatus.Active, cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<Deactivated> context, CancellationToken cancellationToken = default)
    {
        await SetStatusAsync(Guard.AgainstNull(context).PrimitiveEvent.Id, ClientStatus.Deactivated, cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<DisplayNameSet> context, CancellationToken cancellationToken = default)
    {
        await UpdateAsync(Guard.AgainstNull(context).PrimitiveEvent.Id, model => model.DisplayName = context.Event.DisplayName, cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<GrantTypeAdded> context, CancellationToken cancellationToken = default)
    {
        await UpdateAsync(Guard.AgainstNull(context).PrimitiveEvent.Id, model => model.GrantTypes = Add(model.GrantTypes, context.Event.GrantType), cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<GrantTypeRemoved> context, CancellationToken cancellationToken = default)
    {
        await UpdateAsync(Guard.AgainstNull(context).PrimitiveEvent.Id, model => model.GrantTypes = Remove(model.GrantTypes, context.Event.GrantType), cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<IdentitySet> context, CancellationToken cancellationToken = default)
    {
        await UpdateAsync(Guard.AgainstNull(context).PrimitiveEvent.Id, model => model.IdentityId = context.Event.IdentityId, cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<JsonWebKeySetSet> context, CancellationToken cancellationToken = default)
    {
        await UpdateAsync(Guard.AgainstNull(context).PrimitiveEvent.Id, model => model.JsonWebKeySet = string.IsNullOrWhiteSpace(context.Event.JsonWebKeySet) ? null : context.Event.JsonWebKeySet, cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<PostLogoutRedirectUriAdded> context, CancellationToken cancellationToken = default)
    {
        await UpdateAsync(Guard.AgainstNull(context).PrimitiveEvent.Id, model => model.PostLogoutRedirectUris = Add(model.PostLogoutRedirectUris, context.Event.Uri), cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<PostLogoutRedirectUriRemoved> context, CancellationToken cancellationToken = default)
    {
        await UpdateAsync(Guard.AgainstNull(context).PrimitiveEvent.Id, model => model.PostLogoutRedirectUris = Remove(model.PostLogoutRedirectUris, context.Event.Uri), cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<RedirectUriAdded> context, CancellationToken cancellationToken = default)
    {
        await UpdateAsync(Guard.AgainstNull(context).PrimitiveEvent.Id, model => model.RedirectUris = Add(model.RedirectUris, context.Event.Uri), cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<RedirectUriRemoved> context, CancellationToken cancellationToken = default)
    {
        await UpdateAsync(Guard.AgainstNull(context).PrimitiveEvent.Id, model => model.RedirectUris = Remove(model.RedirectUris, context.Event.Uri), cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<Registered> context, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(context);

        // the row has already been added when only the publishing of the message has failed, and this is a retry
        if (!await accessDbContext.Clients.AnyAsync(item => item.Id == context.PrimitiveEvent.Id, cancellationToken))
        {
            var model = new SqlServer.Models.Client
            {
                Id = context.PrimitiveEvent.Id,
                ClientId = context.Event.ClientId,
                DisplayName = context.Event.DisplayName,
                ClientType = (int)context.Event.ClientType,
                ApplicationType = (int)context.Event.ApplicationType,
                ConsentType = (int)context.Event.ConsentType,
                Status = (int)ClientStatus.Active
            };

            accessDbContext.Clients.Add(model);

            await ProjectApplicationAsync(model, cancellationToken);

            await accessDbContext.SaveChangesAsync(cancellationToken);
        }

        logger.LogDebug("[Client.Registered] : id = '{Id}' / client id = '{ClientId}'", context.PrimitiveEvent.Id, context.Event.ClientId);

        await bus.PublishAsync(new ClientRegistered
        {
            Id = context.PrimitiveEvent.Id,
            ClientId = context.Event.ClientId
        }, cancellationToken: cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<Removed> context, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(context);

        var model = await accessDbContext.Clients.FirstOrDefaultAsync(item => item.Id == context.PrimitiveEvent.Id, cancellationToken);

        // the row has already been removed when only the publishing of the message has failed, and this is a retry
        if (model != null)
        {
            // the client's tokens and authorizations go with it, so that the client id may be registered again
            await accessDbContext.ClientTokens.Where(item => item.Application!.Id == model.Id).ExecuteDeleteAsync(cancellationToken);
            await accessDbContext.ClientAuthorizations.Where(item => item.Application!.Id == model.Id).ExecuteDeleteAsync(cancellationToken);
            await accessDbContext.ClientApplications.Where(item => item.Id == model.Id).ExecuteDeleteAsync(cancellationToken);

            accessDbContext.Clients.Remove(model);

            await accessDbContext.SaveChangesAsync(cancellationToken);
        }

        var clientId = model?.ClientId ?? context.Event.ClientId;

        logger.LogDebug("[Client.Removed] : id = '{Id}' / client id = '{ClientId}'", context.PrimitiveEvent.Id, clientId);

        await bus.PublishAsync(new ClientRemoved
        {
            Id = context.PrimitiveEvent.Id,
            ClientId = clientId
        }, cancellationToken: cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<ScopeAdded> context, CancellationToken cancellationToken = default)
    {
        await UpdateAsync(Guard.AgainstNull(context).PrimitiveEvent.Id, model => model.Scopes = Add(model.Scopes, context.Event.Scope), cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<ScopeRemoved> context, CancellationToken cancellationToken = default)
    {
        await UpdateAsync(Guard.AgainstNull(context).PrimitiveEvent.Id, model => model.Scopes = Remove(model.Scopes, context.Event.Scope), cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<SecretSet> context, CancellationToken cancellationToken = default)
    {
        await UpdateAsync(Guard.AgainstNull(context).PrimitiveEvent.Id, model =>
        {
            model.SecretHash = context.Event.SecretHash;
            model.SecretSetAt = context.Event.SetAt;
            model.SecretExpiresAt = context.Event.ExpiresAt;
        }, cancellationToken);
    }

    // new lists are assigned so that EF Core detects the change to the JSON column
    private static List<string> Add(List<string> values, string value)
    {
        return values.Contains(value) ? values : [.. values, value];
    }

    private static List<string> Remove(List<string> values, string value)
    {
        return values.Where(item => !item.Equals(value, StringComparison.Ordinal)).ToList();
    }

    private async Task SetStatusAsync(Guid id, ClientStatus status, CancellationToken cancellationToken)
    {
        var model = await UpdateAsync(id, item => item.Status = (int)status, cancellationToken);

        if (model == null)
        {
            return;
        }

        logger.LogDebug("[Client.StatusSet] : id = '{Id}' / status = '{Status}'", id, status);

        await bus.PublishAsync(new ClientStatusSet
        {
            Id = model.Id,
            ClientId = model.ClientId,
            Status = model.Status
        }, cancellationToken: cancellationToken);
    }

    private async Task<SqlServer.Models.Client?> UpdateAsync(Guid id, Action<SqlServer.Models.Client> update, CancellationToken cancellationToken)
    {
        var model = await accessDbContext.Clients.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (model == null)
        {
            return null;
        }

        update(model);

        await ProjectApplicationAsync(model, cancellationToken);

        await accessDbContext.SaveChangesAsync(cancellationToken);

        return model;
    }

    private async Task ProjectApplicationAsync(SqlServer.Models.Client model, CancellationToken cancellationToken)
    {
        var application = await accessDbContext.ClientApplications.FirstOrDefaultAsync(item => item.Id == model.Id, cancellationToken);

        if (application == null)
        {
            application = new();

            accessDbContext.ClientApplications.Add(application);
        }

        model.ApplyTo(application);
    }
}
