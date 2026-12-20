using NUnit.Framework;
using OpenIddict.EntityFrameworkCore.Models;
using Shuttle.Access.SqlServer;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Shuttle.Access.Tests;

[TestFixture]
public class ClientApplicationFixture
{
    private static Access.SqlServer.Models.Client GetClient(ClientType clientType = ClientType.Confidential)
    {
        return new()
        {
            Id = Guid.NewGuid(),
            ClientId = "service",
            DisplayName = "Service",
            ClientType = (int)clientType,
            ApplicationType = (int)ClientApplicationType.Web,
            ConsentType = (int)ClientConsentType.Implicit,
            GrantTypes = [ClientGrantTypes.ClientCredentials],
            Scopes = [AccessScopes.Access],
            SecretHash = [1, 2, 3],
            SecretExpiresAt = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero),
            Status = (int)ClientStatus.Active
        };
    }

    [Test]
    public void Should_map_a_confidential_client_credentials_client()
    {
        var application = new OpenIddictEntityFrameworkCoreApplication<Guid>();
        var client = GetClient();

        client.ApplyTo(application);

        Assert.That(application.Id, Is.EqualTo(client.Id));
        Assert.That(application.ClientType, Is.EqualTo(ClientTypes.Confidential));
        Assert.That(application.ClientSecret, Is.EqualTo(Convert.ToBase64String([1, 2, 3])));
        Assert.That(application.Properties, Does.Contain(ClientApplicationExtensions.SecretExpiresAtProperty));
        Assert.That(application.Requirements, Is.Null);

        var permissions = client.GetPermissions();

        Assert.That(permissions, Does.Contain(Permissions.Endpoints.Token));
        Assert.That(permissions, Does.Contain(Permissions.Endpoints.Introspection));
        Assert.That(permissions, Does.Contain(Permissions.Endpoints.Revocation));
        Assert.That(permissions, Does.Contain(Permissions.GrantTypes.ClientCredentials));
        Assert.That(permissions, Does.Contain(Permissions.Prefixes.Scope + AccessScopes.Access));
        Assert.That(permissions, Does.Not.Contain(Permissions.Endpoints.Authorization));
    }

    [Test]
    public void Should_map_a_public_authorization_code_client()
    {
        var application = new OpenIddictEntityFrameworkCoreApplication<Guid>();
        var client = GetClient(ClientType.Public);

        client.GrantTypes = [ClientGrantTypes.AuthorizationCode, ClientGrantTypes.RefreshToken];
        client.RedirectUris = ["https://app.example.com/callback"];

        client.ApplyTo(application);

        Assert.That(application.ClientType, Is.EqualTo(ClientTypes.Public));
        Assert.That(application.ClientSecret, Is.Null);
        Assert.That(application.RedirectUris, Does.Contain("https://app.example.com/callback"));
        Assert.That(application.Requirements, Does.Contain(Requirements.Features.ProofKeyForCodeExchange));

        var permissions = client.GetPermissions();

        Assert.That(permissions, Does.Contain(Permissions.Endpoints.Authorization));
        Assert.That(permissions, Does.Contain(Permissions.ResponseTypes.Code));
        Assert.That(permissions, Does.Contain(Permissions.GrantTypes.RefreshToken));
        Assert.That(permissions, Does.Not.Contain(Permissions.Endpoints.Introspection));
    }

    [TestCase(ClientStatus.Deactivated)]
    [TestCase(ClientStatus.Removed)]
    public void Should_give_an_inactive_client_no_permissions(ClientStatus status)
    {
        var application = new OpenIddictEntityFrameworkCoreApplication<Guid>();
        var client = GetClient();

        client.Status = (int)status;

        client.ApplyTo(application);

        Assert.That(application.Permissions, Is.Null);
    }

    [Test]
    public void Should_give_a_client_without_grant_types_no_permissions()
    {
        var client = GetClient();

        client.GrantTypes = [];

        Assert.That(client.GetPermissions(), Is.Empty);
    }
}
