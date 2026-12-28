using Refit;

namespace Shuttle.Access.RestClient.v1;

/// <summary>
///     Access to the data of a tenant that is given for a limited time.  An application calls these as itself, and states for
///     whom it is acting.
/// </summary>
public interface ITenantAccessApi
{
    [Post("/v1/tenant-access-grants/{id}/activate")]
    Task<IApiResponse> ActivateAsync(Guid id, WebApi.Contracts.v1.TenantAccessGrantDecision message, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Adds the identifiers of the records that were returned or changed to the access log, before the response is sent.
    /// </summary>
    [Post("/v1/tenant-access/{logId}/records")]
    Task<IApiResponse> AddRecordsAsync(Guid logId, WebApi.Contracts.v1.AddTenantAccessRecords message, CancellationToken cancellationToken = default);

    [Post("/v1/tenant-access-grants/{id}/approve")]
    Task<IApiResponse> ApproveAsync(Guid id, WebApi.Contracts.v1.ApproveTenantAccess message, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Decides whether the data of a tenant may be accessed.  The access may only take place when the response is successful
    ///     and `IsAllowed` is <c>true</c>.
    /// </summary>
    [Post("/v1/tenant-access/authorize")]
    Task<IApiResponse<WebApi.Contracts.v1.TenantAccessDecision>> AuthorizeAsync(WebApi.Contracts.v1.AuthorizeTenantAccess message, CancellationToken cancellationToken = default);

    [Post("/v1/tenant-access-grants/{id}/decline")]
    Task<IApiResponse> DeclineAsync(Guid id, WebApi.Contracts.v1.TenantAccessGrantDecision message, CancellationToken cancellationToken = default);

    [Get("/v1/tenant-access-grants/{id}")]
    Task<IApiResponse<WebApi.Contracts.v1.TenantAccessGrant>> GetAsync(Guid id, bool shouldIncludeInternal = false, CancellationToken cancellationToken = default);

    [Post("/v1/tenant-access-grants")]
    Task<IApiResponse<WebApi.Contracts.v1.TenantAccessGrantIdentifier>> GrantAsync(WebApi.Contracts.v1.GrantTenantAccess message, CancellationToken cancellationToken = default);

    [Post("/v1/tenant-access-grants/{id}/review-alert")]
    Task<IApiResponse> RecordReviewAlertAsync(Guid id, CancellationToken cancellationToken = default);

    [Post("/v1/tenant-access-scopes")]
    Task<IApiResponse> RegisterScopesAsync(WebApi.Contracts.v1.RegisterTenantAccessScopes message, CancellationToken cancellationToken = default);

    [Post("/v1/tenant-access-grants/{id}/release-notification")]
    Task<IApiResponse> ReleaseNotificationAsync(Guid id, WebApi.Contracts.v1.TenantAccessGrantDecision message, CancellationToken cancellationToken = default);

    [Post("/v1/tenant-access-grants/request")]
    Task<IApiResponse<WebApi.Contracts.v1.TenantAccessGrantIdentifier>> RequestAsync(WebApi.Contracts.v1.RequestTenantAccess message, CancellationToken cancellationToken = default);

    [Post("/v1/tenant-access-grants/emergency")]
    Task<IApiResponse<WebApi.Contracts.v1.TenantAccessGrantIdentifier>> RequestEmergencyAsync(WebApi.Contracts.v1.RequestEmergencyTenantAccess message, CancellationToken cancellationToken = default);

    [Post("/v1/tenant-access-grants/{id}/review")]
    Task<IApiResponse> ReviewAsync(Guid id, WebApi.Contracts.v1.ReviewEmergencyTenantAccess message, CancellationToken cancellationToken = default);

    [Post("/v1/tenant-access-grants/{id}/revoke")]
    Task<IApiResponse> RevokeAsync(Guid id, WebApi.Contracts.v1.TenantAccessGrantDecision message, CancellationToken cancellationToken = default);

    [Post("/v1/tenant-access-grants/search")]
    Task<IApiResponse<List<WebApi.Contracts.v1.TenantAccessGrant>>> SearchAsync(WebApi.Contracts.v1.TenantAccessGrant.Specification specification, CancellationToken cancellationToken = default);

    [Post("/v1/tenant-access-log/search")]
    Task<IApiResponse<List<WebApi.Contracts.v1.TenantAccessLog>>> SearchLogAsync(WebApi.Contracts.v1.TenantAccessLog.Specification specification, CancellationToken cancellationToken = default);
}
