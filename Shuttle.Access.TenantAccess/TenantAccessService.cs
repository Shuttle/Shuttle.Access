using Microsoft.Extensions.Options;
using Shuttle.Access.AspNetCore;
using Shuttle.Contract;

namespace Shuttle.Access.TenantAccess;

public class TenantAccessService(ISessionContext sessionContext, IOptions<TenantAccessApplicationOptions> tenantAccessApplicationOptions, ITenantAccessClient tenantAccessClient, ITenantAccessGrantPolicy tenantAccessGrantPolicy) : ITenantAccessService
{
    private const string UndeclaredOperation = "Undeclared";

    private readonly Dictionary<Guid, WebApi.Contracts.v1.TenantAccessDecision> _decisions = [];
    private IReadOnlyCollection<string> _filterNames = [];
    private bool _isProhibited;
    private TenantAccessMetadata? _metadata;
    private string _operation = UndeclaredOperation;

    public Guid? TenantAccessGrantId { get; private set; }

    public void Begin(TenantAccessMetadata metadata, string operation, IReadOnlyCollection<string> filterNames)
    {
        _metadata = Guard.AgainstNull(metadata);
        _operation = Guard.AgainstEmpty(operation);
        _filterNames = Guard.AgainstNull(filterNames);
    }

    public void Prohibit()
    {
        if (_decisions.Count > 0)
        {
            throw new InvalidOperationException("A tenant has already been accessed by this request.");
        }

        _isProhibited = true;
    }

    public async Task<bool> IsAllowedAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        Guard.AgainstEmpty(tenantId);

        if (!_isProhibited && _metadata is { Scope: null, IsLogged: false })
        {
            return true;
        }

        if (!_decisions.TryGetValue(tenantId, out var decision))
        {
            decision = await AuthorizeAsync(tenantId, cancellationToken);

            _decisions.Add(tenantId, decision);
        }

        TenantAccessGrantId = decision.TenantAccessGrantId;

        return decision.IsAllowed;
    }

    public async Task CompleteAsync(IReadOnlyCollection<TenantAccessRecord> records, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(records);

        foreach (var (tenantId, decision) in _decisions.Where(item => item.Value.IsAllowed))
        {
            var recordIds = records.Where(item => !item.TenantId.HasValue || item.TenantId == tenantId).Select(item => item.Id).Distinct().ToList();

            await tenantAccessClient.AddRecordsAsync(decision.LogId, recordIds, cancellationToken);
        }
    }

    // The decision is made, and logged, by Shuttle.Access.  It is not kept for the next request, so that revoking access takes
    // effect at once.
    private async Task<WebApi.Contracts.v1.TenantAccessDecision> AuthorizeAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        // an endpoint that has not been declared is never available
        var access = _isProhibited ? TenantAccessType.Prohibited : _metadata?.Access ?? TenantAccessType.Prohibited;

        return await tenantAccessClient.AuthorizeAsync(new()
        {
            IdentityId = sessionContext.Session.IdentityId,
            TenantId = tenantId,
            Application = tenantAccessApplicationOptions.Value.Application,
            Scope = _metadata?.Scope,
            Access = (int)access,
            Operation = _operation,
            IsGrantRequired = await IsGrantRequiredAsync(tenantId, cancellationToken),
            IsLogOnly = tenantAccessApplicationOptions.Value.Mode == TenantAccessMode.LogOnly,
            FilterNames = _filterNames.ToList()
        }, cancellationToken);
    }

    private async Task<bool> IsGrantRequiredAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        return _metadata switch
        {
            null => true,
            { Scope: null } => false,
            { Scope: { } scope } => await tenantAccessGrantPolicy.IsGrantRequiredAsync(tenantId, scope, cancellationToken)
        };
    }
}
