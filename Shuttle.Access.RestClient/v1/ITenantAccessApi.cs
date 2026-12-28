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

    [Post("/v1/tenant-access-grants/{id}/approve")]
    Task<IApiResponse> ApproveAsync(Guid id, WebApi.Contracts.v1.ApproveTenantAccess message, CancellationToken cancellationToken = default);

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
}
