using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Shuttle.Access.AspNetCore;
using Shuttle.Access.WebApi.Contracts.v1;
using Shuttle.Contract;

namespace Shuttle.Access.TenantAccess;

// Shuttle.Access applies every rule.  What is checked here only prevents an alert about something that is clearly not valid.
public class TenantAccessEmergencyService(ISessionContext sessionContext, IOptions<AccessOptions> accessOptions, ITenantAccessClient tenantAccessClient, ITenantAccessAlertService tenantAccessAlertService) : ITenantAccessEmergencyService
{
    public async Task<Guid> RequestAsync(RequestEmergencyTenantAccess message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        if (GetInvalidReason(message) is { } reason)
        {
            throw new TenantAccessRejectedException(StatusCodes.Status400BadRequest, reason);
        }

        message.IdentityId = sessionContext.Session.IdentityId;

        await tenantAccessAlertService.SendAsync(new()
        {
            TenantId = message.TenantId,
            Type = (int)TenantAccessGrantType.Emergency,
            TypeName = nameof(TenantAccessGrantType.Emergency),
            Category = message.Category,
            CategoryName = ((EmergencyAccessCategory)message.Category).ToString(),
            TicketReference = message.TicketReference,
            Reason = message.Reason,
            Scopes = message.Scopes.ToList(),
            IsWriteAllowed = message.IsWriteAllowed,
            DurationHours = message.DurationHours,
            RequestedBy = sessionContext.Session.IdentityName
        }, TenantAccessAlert.Requested, cancellationToken);

        return await tenantAccessClient.RequestEmergencyAsync(message, cancellationToken);
    }

    public async Task ApproveAsync(Guid id, ApproveTenantAccess message, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(message);

        var tenantAccessGrant = await GetAsync(id, cancellationToken);

        if (IsRequester(tenantAccessGrant))
        {
            throw new TenantAccessRejectedException(StatusCodes.Status409Conflict, "Emergency access has to be approved by someone other than whoever has requested it.");
        }

        GuardAgainstDecided(tenantAccessGrant);

        message.IdentityId = sessionContext.Session.IdentityId;

        // the alert is about what is approved, which may be less than what was requested
        tenantAccessGrant.IsWriteAllowed = message.IsWriteAllowed ?? tenantAccessGrant.IsWriteAllowed;
        tenantAccessGrant.DurationHours = message.DurationHours ?? tenantAccessGrant.DurationHours;
        tenantAccessGrant.Scopes = message.Scopes ?? tenantAccessGrant.Scopes;

        await tenantAccessAlertService.SendAsync(tenantAccessGrant, TenantAccessAlert.Started, cancellationToken);
        await tenantAccessClient.ApproveAsync(id, message, cancellationToken);
    }

    public async Task ActivateAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var tenantAccessGrant = await GetAsync(id, cancellationToken);

        if (!IsRequester(tenantAccessGrant))
        {
            throw new TenantAccessRejectedException(StatusCodes.Status409Conflict, "Emergency access can only be started without approval by whoever has requested it.");
        }

        GuardAgainstDecided(tenantAccessGrant);

        tenantAccessGrant.IsUnapproved = true;

        await tenantAccessAlertService.SendAsync(tenantAccessGrant, TenantAccessAlert.Started, cancellationToken);
        await tenantAccessClient.ActivateAsync(id, sessionContext.Session.IdentityId, cancellationToken);
    }

    private async Task<WebApi.Contracts.v1.TenantAccessGrant> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var tenantAccessGrant = await tenantAccessClient.FindAsync(Guard.AgainstEmpty(id), true, cancellationToken);

        return tenantAccessGrant is { Type: (int)TenantAccessGrantType.Emergency }
            ? tenantAccessGrant
            : throw new TenantAccessRejectedException(StatusCodes.Status404NotFound, "The emergency access does not exist.");
    }

    // only the name of the requester is available
    private bool IsRequester(WebApi.Contracts.v1.TenantAccessGrant tenantAccessGrant)
    {
        return string.Equals(tenantAccessGrant.RequestedBy, sessionContext.Session.IdentityName, StringComparison.OrdinalIgnoreCase);
    }

    private static void GuardAgainstDecided(WebApi.Contracts.v1.TenantAccessGrant tenantAccessGrant)
    {
        if (tenantAccessGrant.Status != (int)TenantAccessGrantStatus.Requested)
        {
            throw new TenantAccessRejectedException(StatusCodes.Status409Conflict, "The request has been decided on already, or has lapsed.");
        }
    }

    private string? GetInvalidReason(RequestEmergencyTenantAccess message)
    {
        if (message.TenantId == Guid.Empty || message.TenantId == accessOptions.Value.SystemTenantId)
        {
            return "A tenant, other than the system tenant, is required.";
        }

        if (!Enum.IsDefined((EmergencyAccessCategory)message.Category))
        {
            return "A category is required.";
        }

        if (string.IsNullOrWhiteSpace(message.TicketReference) || string.IsNullOrWhiteSpace(message.Reason) || message.Scopes is not { Count: > 0 })
        {
            return "A ticket, a reason and at least one scope are required.";
        }

        // the durations that are available are configured in Shuttle.Access
        if (message.DurationHours < 1)
        {
            return "A duration is required.";
        }

        return string.IsNullOrWhiteSpace(message.LegalBasis) != string.IsNullOrWhiteSpace(message.LegalBasisConfirmedBy)
            ? "The legal basis for not notifying the tenant, and who has confirmed it, have to be provided together."
            : null;
    }
}
