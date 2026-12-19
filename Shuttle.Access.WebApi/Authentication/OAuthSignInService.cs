using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shuttle.Access.Application;
using Shuttle.Contract;
using Shuttle.Mediator;
using RegisterIdentity = Shuttle.Access.Messages.v1.RegisterIdentity;

namespace Shuttle.Access.WebApi;

public class OAuthSignInService(IOptions<AccessOptions> accessOptions, IOptions<ApiOptions> apiOptions, IMediator mediator, MessageDispatcher messageDispatcher, ILogger<OAuthSignInService>? logger = null)
    : IOAuthSignInService
{
    private readonly AccessOptions _accessOptions = Guard.AgainstNull(Guard.AgainstNull(accessOptions).Value);
    private readonly ApiOptions _apiOptions = Guard.AgainstNull(Guard.AgainstNull(apiOptions).Value);
    private readonly ILogger<OAuthSignInService> _logger = logger ?? NullLogger<OAuthSignInService>.Instance;
    private readonly IMediator _mediator = Guard.AgainstNull(mediator);
    private readonly MessageDispatcher _messageDispatcher = Guard.AgainstNull(messageDispatcher);

    public async Task<OAuthSignInResult> SignInAsync(string provider, string identityName, JsonElement data, string application, CancellationToken cancellationToken = default)
    {
        Guard.AgainstEmpty(provider);
        Guard.AgainstEmpty(identityName);
        Guard.AgainstEmpty(application);

        var signInOptions = _apiOptions.GetOAuthSignInOptions(provider);
        var subject = GetSubject(data, signInOptions.SubjectPropertyName);

        var externalIdentityRequest = new ExternalIdentityRequest(IdentitySignInMethods.OAuth, provider, subject, identityName, signInOptions.LinkByName);

        await _mediator.SendAsync(externalIdentityRequest, cancellationToken);

        if (externalIdentityRequest.Result == ExternalIdentityRequestResult.Forbidden)
        {
            LogMessage.ExternalSignInForbidden(_logger, nameof(IdentitySignInMethods.OAuth), provider, identityName);

            return new(null, false);
        }

        var registrationRequested = externalIdentityRequest.Result == ExternalIdentityRequestResult.Unknown && _apiOptions.OAuthRegisterUnknownIdentities;

        if (registrationRequested)
        {
            var identityId = Guid.NewGuid();

            await _messageDispatcher.DispatchAsync(
                () => new RegisterIdentity
                {
                    Id = identityId,
                    Name = identityName,
                    RegisteredBy = provider,
                    AuditTenantId = _accessOptions.SystemTenantId,
                    AuditIdentityName = "system",
                    Activated = true,
                    SignInMethods = (int)IdentitySignInMethods.OAuth,
                    ExternalLogin = string.IsNullOrWhiteSpace(subject)
                        ? null
                        : new()
                        {
                            Method = (int)IdentitySignInMethods.OAuth,
                            Provider = provider,
                            Subject = subject
                        }
                },
                () => new Application.RegisterIdentity(identityId, identityName, string.Empty, [], provider, true, _accessOptions.SystemTenantId, "system")
                    .WithSignInMethods(IdentitySignInMethods.OAuth)
                    .WithExternalLogin(IdentitySignInMethods.OAuth, provider, subject),
                cancellationToken);
        }

        // with immediate consistency a registered identity is available at once; otherwise the next sign-in succeeds
        var sessionRequest = new SessionRequest(externalIdentityRequest.Result == ExternalIdentityRequestResult.Resolved ? externalIdentityRequest.IdentityName : identityName)
            .WithApplication(application)
            .UseDirect();

        await _mediator.SendAsync(sessionRequest, cancellationToken);

        return new(sessionRequest, registrationRequested);
    }

    private static string GetSubject(JsonElement data, string propertyName)
    {
        if (string.IsNullOrWhiteSpace(propertyName) ||
            data.ValueKind != JsonValueKind.Object ||
            !data.TryGetProperty(propertyName, out var value))
        {
            return string.Empty;
        }

        // e.g. GitHub's `id` is a number
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString() ?? string.Empty,
            JsonValueKind.Number => value.GetRawText(),
            _ => string.Empty
        };
    }
}
