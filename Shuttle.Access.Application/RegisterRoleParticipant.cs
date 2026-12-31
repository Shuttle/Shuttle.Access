using Microsoft.Extensions.Options;
using Shuttle.Mediator;
using Shuttle.Recall;
using Shuttle.Recall.SqlServer.Storage;

namespace Shuttle.Access.Application;

public class RegisterRoleParticipant(IOptions<AccessOptions> accessOptions, IEventStore eventStore, IIdKeyRepository idKeyRepository, IPermissionQuery permissionQuery, ITenantQuery tenantQuery) : IParticipant<RegisterRole>
{
    private static readonly TimeSpan PermissionResolutionTimeout = TimeSpan.FromSeconds(25);

    public async Task HandleAsync(RegisterRole message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(eventStore);
        ArgumentNullException.ThrowIfNull(idKeyRepository);
        ArgumentNullException.ThrowIfNull(tenantQuery);

        // a role of an unknown tenant would be stored as an event that the role projection can never project (the role
        // references its tenant), which would stall the projection of every subsequent role event
        if (await tenantQuery.CountAsync(new Query.Tenant.Specification().AddId(message.TenantId), cancellationToken) == 0)
        {
            throw new ApplicationException($"Could not find a tenant with id '{message.TenantId}' for role '{message.Name}'.");
        }

        var permissionIds = new List<Guid>(message.PermissionIds);

        // as with the tenant, a permission that has not been projected would leave the role projection deferring indefinitely
        foreach (var permissionId in permissionIds)
        {
            if (!await permissionQuery.ContainsAsync(new Query.Permission.Specification().AddId(permissionId), cancellationToken))
            {
                throw new ApplicationException($"Could not find a permission with id '{permissionId}' for role '{message.Name}'.");
            }
        }

        foreach (var permissionName in message.PermissionNames)
        {
            var permissionId = await ResolvePermissionIdAsync(permissionName, cancellationToken);

            if (!permissionIds.Contains(permissionId))
            {
                permissionIds.Add(permissionId);
            }
        }

        var stream = await eventStore.GetAsync(message.Id, cancellationToken);
        var aggregate = stream.Get<Role>();
        var isRegistered = !string.IsNullOrWhiteSpace(aggregate.Name);

        // a role that was registered before roles belonged to a tenant is projected to the system tenant
        var tenantId = aggregate.TenantId.Equals(Guid.Empty) ? accessOptions.Value.SystemTenantId : aggregate.TenantId;

        // the id may be supplied by the caller, who may not add permissions to the role of another tenant
        if (isRegistered && !tenantId.Equals(message.TenantId))
        {
            throw new ApplicationException($"The role with id '{message.Id}' does not belong to the tenant with id '{message.TenantId}'.");
        }

        var key = Role.Key(message.Name, message.TenantId);
        var id = await idKeyRepository.FindAsync(key, cancellationToken);

        if (!id.HasValue)
        {
            await idKeyRepository.AddAsync(message.Id, key, cancellationToken);
        }
        else
        {
            if (!id.Value.Equals(message.Id))
            {
                throw new ApplicationException($"There is already a role key '{key}' which is associated with id '{id.Value}'.");
            }
        }

        if (!isRegistered)
        {
            stream.Add(aggregate.Register(message.TenantId, message.Name));
        }

        foreach (var permissionId in permissionIds)
        {
            if (!aggregate.HasPermission(permissionId))
            {
                stream.Add(aggregate.AddPermission(permissionId));
            }
        }

        if (stream.ShouldSave())
        {
            await eventStore.SaveAsync(stream, builder => builder.Audit(message), cancellationToken);
        }
    }

    private async Task<Guid> ResolvePermissionIdAsync(string permissionName, CancellationToken cancellationToken)
    {
        var timeout = DateTimeOffset.Now.Add(PermissionResolutionTimeout);

        Guid? permissionId;

        do
        {
            permissionId = (await permissionQuery.SearchAsync(new Query.Permission.Specification().AddName(permissionName), cancellationToken)).FirstOrDefault()?.Id;

            if (!permissionId.HasValue)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
            }
        } while (!permissionId.HasValue && DateTimeOffset.Now < timeout);

        return permissionId ?? throw new ApplicationException($"Could not find a permission named '{permissionName}'.");
    }
}
