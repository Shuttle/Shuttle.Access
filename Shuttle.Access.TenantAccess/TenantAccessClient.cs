using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Refit;
using Shuttle.Access.RestClient;
using Shuttle.Access.WebApi.Contracts.v1;
using Shuttle.Contract;

namespace Shuttle.Access.TenantAccess;

public class TenantAccessClient(ILogger<TenantAccessClient> logger, IAccessClient accessClient, IOptions<TenantAccessApplicationOptions> tenantAccessApplicationOptions) : ITenantAccessClient
{
    public async Task RegisterScopesAsync(CancellationToken cancellationToken = default)
    {
        await SendAsync(() => accessClient.TenantAccess.RegisterScopesAsync(new() { Scopes = tenantAccessApplicationOptions.Value.Scopes }, cancellationToken), false, cancellationToken);
    }

    public async Task RegisterSubscriptionAsync(string inboxWorkTransportUri, IReadOnlyCollection<string> messageTypes, CancellationToken cancellationToken = default)
    {
        await SendAsync(() => accessClient.Subscriptions.RegisterAsync(new() { InboxWorkTransportUri = inboxWorkTransportUri, MessageTypes = messageTypes.ToList() }, cancellationToken), false, cancellationToken);
    }

    public async Task<IReadOnlyList<WebApi.Contracts.v1.TenantAccessGrant>> SearchAsync(WebApi.Contracts.v1.TenantAccessGrant.Specification specification, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(specification);

        // the identity of the application may be allowed to see more than its own
        specification.Application = tenantAccessApplicationOptions.Value.Application;

        return await GetAsync(() => accessClient.TenantAccess.SearchAsync(specification, cancellationToken), false, cancellationToken);
    }

    public async Task<WebApi.Contracts.v1.TenantAccessGrant?> FindAsync(Guid id, bool shouldIncludeInternal, CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await GetAsync(() => accessClient.TenantAccess.GetAsync(id, shouldIncludeInternal, cancellationToken), true, cancellationToken);

            return result.Application == tenantAccessApplicationOptions.Value.Application ? result : null;
        }
        catch (TenantAccessRejectedException ex) when (ex.StatusCode == StatusCodes.Status404NotFound)
        {
            return null;
        }
    }

    public async Task<Guid> GrantAsync(GrantTenantAccess message, CancellationToken cancellationToken = default)
    {
        return (await GetAsync(() => accessClient.TenantAccess.GrantAsync(message, cancellationToken), true, cancellationToken)).Id;
    }

    public async Task<Guid> RequestAsync(RequestTenantAccess message, CancellationToken cancellationToken = default)
    {
        return (await GetAsync(() => accessClient.TenantAccess.RequestAsync(message, cancellationToken), true, cancellationToken)).Id;
    }

    public async Task<Guid> RequestEmergencyAsync(RequestEmergencyTenantAccess message, CancellationToken cancellationToken = default)
    {
        return (await GetAsync(() => accessClient.TenantAccess.RequestEmergencyAsync(message, cancellationToken), true, cancellationToken)).Id;
    }

    public async Task ApproveAsync(Guid id, ApproveTenantAccess message, CancellationToken cancellationToken = default)
    {
        await SendAsync(() => accessClient.TenantAccess.ApproveAsync(id, message, cancellationToken), true, cancellationToken);
    }

    public async Task ActivateAsync(Guid id, Guid identityId, CancellationToken cancellationToken = default)
    {
        await SendAsync(() => accessClient.TenantAccess.ActivateAsync(id, new() { IdentityId = identityId }, cancellationToken), true, cancellationToken);
    }

    public async Task DeclineAsync(Guid id, Guid identityId, CancellationToken cancellationToken = default)
    {
        await SendAsync(() => accessClient.TenantAccess.DeclineAsync(id, new() { IdentityId = identityId }, cancellationToken), true, cancellationToken);
    }

    public async Task RevokeAsync(Guid id, Guid identityId, CancellationToken cancellationToken = default)
    {
        await SendAsync(() => accessClient.TenantAccess.RevokeAsync(id, new() { IdentityId = identityId }, cancellationToken), true, cancellationToken);
    }

    public async Task ReviewAsync(Guid id, ReviewEmergencyTenantAccess message, CancellationToken cancellationToken = default)
    {
        await SendAsync(() => accessClient.TenantAccess.ReviewAsync(id, message, cancellationToken), true, cancellationToken);
    }

    public async Task ReleaseNotificationAsync(Guid id, Guid identityId, CancellationToken cancellationToken = default)
    {
        await SendAsync(() => accessClient.TenantAccess.ReleaseNotificationAsync(id, new() { IdentityId = identityId }, cancellationToken), true, cancellationToken);
    }

    public async Task RecordReviewAlertAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await SendAsync(() => accessClient.TenantAccess.RecordReviewAlertAsync(id, cancellationToken), true, cancellationToken);
    }

    public async Task<WebApi.Contracts.v1.TenantAccessDecision> AuthorizeAsync(AuthorizeTenantAccess message, CancellationToken cancellationToken = default)
    {
        return await GetAsync(() => accessClient.TenantAccess.AuthorizeAsync(message, cancellationToken), false, cancellationToken);
    }

    public async Task AddRecordsAsync(Guid logId, IReadOnlyCollection<Guid> recordIds, CancellationToken cancellationToken = default)
    {
        await SendAsync(() => accessClient.TenantAccess.AddRecordsAsync(logId, new() { RecordIds = recordIds.ToList() }, cancellationToken), false, cancellationToken);
    }

    public async Task<IReadOnlyList<TenantAccessLog>> SearchLogAsync(TenantAccessLog.Specification specification, CancellationToken cancellationToken = default)
    {
        Guard.AgainstNull(specification).Application = tenantAccessApplicationOptions.Value.Application;

        return await GetAsync(() => accessClient.TenantAccess.SearchLogAsync(specification, cancellationToken), false, cancellationToken);
    }

    private async Task<T> GetAsync<T>(Func<Task<IApiResponse<T>>> sendAsync, bool isRejectable, CancellationToken cancellationToken) where T : class
    {
        T? content = null;

        await SendAsync(async () =>
        {
            var response = await sendAsync();

            content = response.Content;

            return response;
        }, isRejectable, cancellationToken);

        if (content != null)
        {
            return content;
        }

        logger.LogError("Shuttle.Access returned no content for tenant access.");

        throw new TenantAccessUnavailableException();
    }

    private async Task SendAsync(Func<Task<IApiResponse>> sendAsync, bool isRejectable, CancellationToken cancellationToken)
    {
        IApiResponse response;

        try
        {
            response = await sendAsync();
        }
        // whatever the reason, e.g. that no token could be obtained
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Shuttle.Access could not be reached for tenant access.");

            throw new TenantAccessUnavailableException(ex);
        }

        if (response.IsSuccessful)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();

        var message = GetMessage((response.Error as Refit.ApiException)?.Content);

        if (isRejectable && (response.StatusCode == HttpStatusCode.NotFound || (message != null && response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden or HttpStatusCode.Conflict)))
        {
            throw new TenantAccessRejectedException((int)response.StatusCode!, message ?? "The tenant access does not exist.");
        }

        // without an explanation it is the application itself that has no permission
        logger.LogError(response.Error, "Shuttle.Access refused a call for tenant access with status code '{StatusCode}': {Message}", response.StatusCode, message);

        throw new TenantAccessUnavailableException(response.Error);
    }

    // either a text or a problem with the `detail`
    private static string? GetMessage(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(content);

            return document.RootElement.ValueKind switch
            {
                JsonValueKind.String => document.RootElement.GetString(),
                JsonValueKind.Object when document.RootElement.TryGetProperty("detail", out var detail) => detail.GetString(),
                _ => null
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
