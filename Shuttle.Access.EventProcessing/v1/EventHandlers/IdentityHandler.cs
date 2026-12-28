using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Shuttle.Access.Events.Identity.v1;
using Shuttle.Access.Messages.v1;
using Shuttle.Access.SqlServer;
using Shuttle.Contract;
using Shuttle.Hopper;
using Shuttle.Recall;
using RoleRemoved = Shuttle.Access.Events.Identity.v1.RoleRemoved;
using TenantRemoved = Shuttle.Access.Events.Identity.v1.TenantRemoved;

namespace Shuttle.Access.EventProcessing.v1.EventHandlers;

public class IdentityHandler(ILogger<IdentityHandler> logger, AccessDbContext accessDbContext, IRoleQuery roleQuery, ITenantQuery tenantQuery, ISessionQuery sessionQuery, IBus bus)
    :
        IEventHandler<Registered>,
        IEventHandler<RoleAdded>,
        IEventHandler<RoleRemoved>,
        IEventHandler<TenantAdded>,
        IEventHandler<TenantRemoved>,
        IEventHandler<Removed>,
        IEventHandler<Activated>,
        IEventHandler<NameSet>,
        IEventHandler<DescriptionSet>,
        IEventHandler<AlternateNameAdded>,
        IEventHandler<AlternateNameRemoved>,
        IEventHandler<AuthenticatorRegistered>,
        IEventHandler<AuthenticatorRemoved>,
        IEventHandler<SignInMethodsSet>,
        IEventHandler<ExternalLoginLinked>,
        IEventHandler<ExternalLoginUnlinked>
{
    private readonly AccessDbContext _accessDbContext = Guard.AgainstNull(accessDbContext);
    private readonly IBus _bus = Guard.AgainstNull(bus);
    private readonly ILogger<IdentityHandler> _logger = Guard.AgainstNull(logger);
    private readonly IRoleQuery _roleQuery = Guard.AgainstNull(roleQuery);
    private readonly ISessionQuery _sessionQuery = Guard.AgainstNull(sessionQuery);
    private readonly ITenantQuery _tenantQuery = Guard.AgainstNull(tenantQuery);

    public async Task HandleAsync(IEventHandlerContext<Activated> context, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(context);

        var model = (await _accessDbContext.Identities.FirstOrDefaultAsync(item => item.Id == context.PrimitiveEvent.Id, cancellationToken))
            .GuardAgainstRecordNotFound(context.PrimitiveEvent.Id);

        model.DateActivated = context.Event.DateActivated;

        await _accessDbContext.SaveChangesAsync(cancellationToken);

        _logger.LogDebug("[Activated] : id = '{PrimitiveEventId}' / date activated = '{DateActivated:O}'", context.PrimitiveEvent.Id, context.Event.DateActivated);

        await _bus.PublishAsync(new IdentityActivated
        {
            Id = model.Id,
            Name = model.Name,
            DateActivated = context.Event.DateActivated
        }, cancellationToken: cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<AlternateNameAdded> context, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(context);

        // the row has already been added when only the publishing of the message has failed, and this is a retry
        if (!await _accessDbContext.IdentityAlternateNames.AnyAsync(item => item.IdentityId == context.PrimitiveEvent.Id && item.Name == context.Event.Name, cancellationToken))
        {
            _accessDbContext.IdentityAlternateNames.Add(new()
            {
                IdentityId = context.PrimitiveEvent.Id,
                Name = context.Event.Name
            });

            await _accessDbContext.SaveChangesAsync(cancellationToken);
        }

        _logger.LogDebug("[AlternateNameAdded] : id = '{PrimitiveEventId}' / name = '{Name}'", context.PrimitiveEvent.Id, context.Event.Name);

        await _bus.PublishAsync(new IdentityAlternateNameAdded
        {
            Id = context.PrimitiveEvent.Id,
            Name = context.Event.Name
        }, cancellationToken: cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<AlternateNameRemoved> context, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(context);

        var model = await _accessDbContext.IdentityAlternateNames.FirstOrDefaultAsync(item => item.IdentityId == context.PrimitiveEvent.Id && item.Name == context.Event.Name, cancellationToken);

        // the row has already been removed when only the publishing of the message has failed, and this is a retry
        if (model != null)
        {
            _accessDbContext.IdentityAlternateNames.Remove(model);

            await _accessDbContext.SaveChangesAsync(cancellationToken);
        }

        _logger.LogDebug("[AlternateNameRemoved] : id = '{PrimitiveEventId}' / name = '{Name}'", context.PrimitiveEvent.Id, context.Event.Name);

        await _bus.PublishAsync(new IdentityAlternateNameRemoved
        {
            Id = context.PrimitiveEvent.Id,
            Name = context.Event.Name
        }, cancellationToken: cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<AuthenticatorRegistered> context, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(context);

        var model = (await _accessDbContext.Identities.FirstOrDefaultAsync(item => item.Id == context.PrimitiveEvent.Id, cancellationToken))
            .GuardAgainstRecordNotFound(context.PrimitiveEvent.Id);

        // the secret and the recovery code hashes stay in the event stream; the read model only shows that MFA is on
        model.AuthenticatorRegisteredAt = context.Event.RegisteredAt;

        await _accessDbContext.SaveChangesAsync(cancellationToken);

        _logger.LogDebug("[AuthenticatorRegistered] : id = '{PrimitiveEventId}'", context.PrimitiveEvent.Id);
    }

    public async Task HandleAsync(IEventHandlerContext<AuthenticatorRemoved> context, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(context);

        var model = (await _accessDbContext.Identities.FirstOrDefaultAsync(item => item.Id == context.PrimitiveEvent.Id, cancellationToken))
            .GuardAgainstRecordNotFound(context.PrimitiveEvent.Id);

        model.AuthenticatorRegisteredAt = null;

        await _accessDbContext.SaveChangesAsync(cancellationToken);

        _logger.LogDebug("[AuthenticatorRemoved] : id = '{PrimitiveEventId}'", context.PrimitiveEvent.Id);
    }

    public async Task HandleAsync(IEventHandlerContext<ExternalLoginLinked> context, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(context);

        var method = (int)context.Event.Method;

        if (await _accessDbContext.IdentityExternalLogins.AnyAsync(item => item.Method == method && item.Provider == context.Event.Provider && item.Subject == context.Event.Subject, cancellationToken))
        {
            return;
        }

        _accessDbContext.IdentityExternalLogins.Add(new()
        {
            Id = Guid.NewGuid(),
            IdentityId = context.PrimitiveEvent.Id,
            Method = method,
            Provider = context.Event.Provider,
            Subject = context.Event.Subject,
            LinkedAt = context.Event.LinkedAt
        });

        await _accessDbContext.SaveChangesAsync(cancellationToken);

        _logger.LogDebug("[ExternalLoginLinked] : id = '{PrimitiveEventId}' / method = '{Method}' / provider = '{Provider}'", context.PrimitiveEvent.Id, context.Event.Method, context.Event.Provider);
    }

    public async Task HandleAsync(IEventHandlerContext<ExternalLoginUnlinked> context, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(context);

        var method = (int)context.Event.Method;

        var model = await _accessDbContext.IdentityExternalLogins.FirstOrDefaultAsync(item => item.IdentityId == context.PrimitiveEvent.Id && item.Method == method && item.Provider == context.Event.Provider && item.Subject == context.Event.Subject, cancellationToken);

        if (model != null)
        {
            _accessDbContext.IdentityExternalLogins.Remove(model);

            await _accessDbContext.SaveChangesAsync(cancellationToken);
        }

        // a session may have been established through the login
        await _sessionQuery.RemoveAsync(new Query.Session.Specification().WithIdentityId(context.PrimitiveEvent.Id), cancellationToken);

        _logger.LogDebug("[ExternalLoginUnlinked] : id = '{PrimitiveEventId}' / method = '{Method}' / provider = '{Provider}'", context.PrimitiveEvent.Id, context.Event.Method, context.Event.Provider);
    }

    public async Task HandleAsync(IEventHandlerContext<SignInMethodsSet> context, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(context);

        var model = (await _accessDbContext.Identities.FirstOrDefaultAsync(item => item.Id == context.PrimitiveEvent.Id, cancellationToken))
            .GuardAgainstRecordNotFound(context.PrimitiveEvent.Id);

        var previous = (IdentitySignInMethods)model.SignInMethods;

        model.SignInMethods = (int)context.Event.SignInMethods;

        await _accessDbContext.SaveChangesAsync(cancellationToken);

        // a session may have been established through a method that is no longer allowed
        if ((previous & ~context.Event.SignInMethods) != IdentitySignInMethods.None)
        {
            await _sessionQuery.RemoveAsync(new Query.Session.Specification().WithIdentityId(context.PrimitiveEvent.Id), cancellationToken);
        }

        _logger.LogDebug("[SignInMethodsSet] : id = '{PrimitiveEventId}' / sign-in methods = '{SignInMethods}'", context.PrimitiveEvent.Id, context.Event.SignInMethods);

        await _bus.PublishAsync(new IdentitySignInMethodsSet
        {
            Id = model.Id,
            Name = model.Name,
            SignInMethods = (int)context.Event.SignInMethods
        }, cancellationToken: cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<DescriptionSet> context, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(context);

        var model = (await _accessDbContext.Identities.FirstOrDefaultAsync(item => item.Id == context.PrimitiveEvent.Id, cancellationToken))
            .GuardAgainstRecordNotFound(context.PrimitiveEvent.Id);

        model.Description = context.Event.Description;

        await _accessDbContext.SaveChangesAsync(cancellationToken);

        _logger.LogDebug("[NameSet] : id = '{PrimitiveEventId}' / description = '{Description}'", context.PrimitiveEvent.Id, context.Event.Description);

        await _bus.PublishAsync(new IdentityDescriptionSet
        {
            Id = model.Id,
            Description = model.Description
        }, cancellationToken: cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<NameSet> context, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(context);

        var model = (await _accessDbContext.Identities.FirstOrDefaultAsync(item => item.Id == context.PrimitiveEvent.Id, cancellationToken))
            .GuardAgainstRecordNotFound(context.PrimitiveEvent.Id);

        model.Name = context.Event.Name;

        await _accessDbContext.SaveChangesAsync(cancellationToken);

        _logger.LogDebug("[NameSet] : id = '{PrimitiveEventId}' / name = '{Name}'", context.PrimitiveEvent.Id, context.Event.Name);

        await _bus.PublishAsync(new IdentityNameSet
        {
            Id = model.Id,
            Name = model.Name
        }, cancellationToken: cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<Registered> context, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(context);

        // the row has already been added when only the publishing of the message has failed, and this is a retry
        if (!await _accessDbContext.Identities.AnyAsync(item => item.Id == context.PrimitiveEvent.Id, cancellationToken))
        {
            _accessDbContext.Identities.Add(new()
            {
                Id = context.PrimitiveEvent.Id,
                Name = context.Event.Name,
                Description = context.Event.Description,
                DateRegistered = context.Event.DateRegistered,
                RegisteredBy = context.Event.RegisteredBy,
                SignInMethods = (int)(context.Event.SignInMethods ?? Identity.DefaultSignInMethods)
            });

            await _accessDbContext.SaveChangesAsync(cancellationToken);
        }

        _logger.LogDebug("[Registered] : id = '{PrimitiveEventId}' / name = '{Name}' / activated = '{Activated}' / date registered = '{DateRegistered}' / registered by = '{RegisteredBy}'", context.PrimitiveEvent.Id, context.Event.Name, context.Event.Activated, context.Event.DateRegistered, context.Event.RegisteredBy);

        await _bus.PublishAsync(new IdentityRegistered
        {
            Id = context.PrimitiveEvent.Id,
            Name = context.Event.Name,
            RegisteredBy = context.Event.RegisteredBy,
            Activated = context.Event.Activated
        }, cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<Removed> context, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(context);

        await _sessionQuery.RemoveAsync(new Query.Session.Specification().WithIdentityId(context.PrimitiveEvent.Id), cancellationToken);

        var model = await _accessDbContext.Identities.FirstOrDefaultAsync(item => item.Id == context.PrimitiveEvent.Id, cancellationToken);

        // the row has already been removed when only the publishing of the message has failed, and this is a retry
        if (model != null)
        {
            _accessDbContext.Identities.Remove(model);

            await _accessDbContext.SaveChangesAsync(cancellationToken);
        }

        _logger.LogDebug("[Removed] : id = '{PrimitiveEventId}'", context.PrimitiveEvent.Id);

        await _bus.PublishAsync(new IdentityRemoved
        {
            Id = context.PrimitiveEvent.Id,
            Name = model?.Name ?? context.Event.Name
        }, cancellationToken: cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<RoleAdded> context, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(context);

        var roleModel = (await _roleQuery.SearchAsync(new Query.Role.Specification().AddId(context.Event.RoleId), cancellationToken)).FirstOrDefault();

        if (roleModel == null ||
            !await _tenantQuery.ContainsAsync(new Query.Tenant.Specification().AddId(roleModel.TenantId), cancellationToken))
        {
            context.Defer();
            return;
        }

        // the row has already been added when only the publishing of the message has failed, and this is a retry
        if (!await _accessDbContext.IdentityRoles.AnyAsync(item => item.IdentityId == context.PrimitiveEvent.Id && item.RoleId == context.Event.RoleId, cancellationToken))
        {
            if (!await _accessDbContext.IdentityTenants.AnyAsync(item => item.IdentityId == context.PrimitiveEvent.Id && item.TenantId == roleModel.TenantId, cancellationToken))
            {
                _accessDbContext.IdentityTenants.Add(new()
                {
                    IdentityId = context.PrimitiveEvent.Id,
                    TenantId = roleModel.TenantId
                });
            }

            _accessDbContext.IdentityRoles.Add(new()
            {
                IdentityId = context.PrimitiveEvent.Id,
                RoleId = context.Event.RoleId,
                TenantId = roleModel.TenantId
            });

            await _accessDbContext.SaveChangesAsync(cancellationToken);
        }

        _logger.LogDebug("[RoleAdded] : id = '{PrimitiveEventId}' / role id = '{RoleId}'", context.PrimitiveEvent.Id, context.Event.RoleId);

        await _bus.PublishAsync(new IdentityRoleAdded
        {
            IdentityId = context.PrimitiveEvent.Id,
            RoleId = context.Event.RoleId
        }, cancellationToken: cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<RoleRemoved> context, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(context);

        var model = await _accessDbContext.IdentityRoles.FirstOrDefaultAsync(item => item.IdentityId == context.PrimitiveEvent.Id && item.RoleId == context.Event.RoleId, cancellationToken);

        // the row has already been removed when only the publishing of the message has failed, and this is a retry
        if (model != null)
        {
            _accessDbContext.IdentityRoles.Remove(model);

            await _accessDbContext.SaveChangesAsync(cancellationToken);
        }

        _logger.LogDebug("[RoleRemoved] : id = '{PrimitiveEventId}' / role id = '{RoleId}'", context.PrimitiveEvent.Id, context.Event.RoleId);

        await _bus.PublishAsync(new IdentityRoleRemoved
        {
            IdentityId = context.PrimitiveEvent.Id,
            RoleId = context.Event.RoleId
        }, cancellationToken: cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<TenantAdded> context, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(context);

        var tenantModel = (await _tenantQuery.SearchAsync(new Query.Tenant.Specification().AddId(context.Event.TenantId), cancellationToken)).FirstOrDefault();

        if (tenantModel == null)
        {
            context.Defer();
            return;
        }

        // the row has also been added already when a role in the tenant was added first
        // the row has already been added when only the publishing of the message has failed, and this is a retry
        if (!await _accessDbContext.IdentityTenants.AnyAsync(item => item.IdentityId == context.PrimitiveEvent.Id && item.TenantId == context.Event.TenantId, cancellationToken))
        {
            _accessDbContext.IdentityTenants.Add(new()
            {
                IdentityId = context.PrimitiveEvent.Id,
                TenantId = context.Event.TenantId
            });

            await _accessDbContext.SaveChangesAsync(cancellationToken);
        }

        _logger.LogDebug("[TenantAdded] : id = '{PrimitiveEventId}' / tenant id = '{TenantId}'", context.PrimitiveEvent.Id, context.Event.TenantId);

        await _bus.PublishAsync(new IdentityTenantAdded
        {
            IdentityId = context.PrimitiveEvent.Id,
            TenantId = context.Event.TenantId
        }, cancellationToken: cancellationToken);
    }

    public async Task HandleAsync(IEventHandlerContext<TenantRemoved> context, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(context);

        var model = await _accessDbContext.IdentityTenants.FirstOrDefaultAsync(item => item.IdentityId == context.PrimitiveEvent.Id && item.TenantId == context.Event.TenantId, cancellationToken);

        // the row has already been removed when only the publishing of the message has failed, and this is a retry
        if (model != null)
        {
            _accessDbContext.IdentityTenants.Remove(model);

            await _accessDbContext.SaveChangesAsync(cancellationToken);
        }

        _logger.LogDebug("[TenantRemoved] : id = '{PrimitiveEventId}' / tenant id = '{TenantId}'", context.PrimitiveEvent.Id, context.Event.TenantId);

        await _bus.PublishAsync(new IdentityTenantRemoved
        {
            IdentityId = context.PrimitiveEvent.Id,
            TenantId = context.Event.TenantId
        }, cancellationToken: cancellationToken);
    }
}