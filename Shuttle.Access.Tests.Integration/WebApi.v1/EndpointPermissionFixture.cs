using Microsoft.AspNetCore.Routing;
using NUnit.Framework;
using Shuttle.Access.AspNetCore;

namespace Shuttle.Access.Tests.Integration.WebApi.v1;

/// <summary>
///     `Register` explicitly permits a caller to register a new entity, but not to change an existing one, which requires
///     `Manage`.  `Manage` also permits a caller to register an entity.
/// </summary>
[TestFixture]
public class EndpointPermissionFixture
{
    private FixtureWebApplicationFactory _factory = null!;
    private List<EndpointPermission> _endpoints = null!;

    private record EndpointPermission(string Method, string Route, string Permission);

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new();

        _endpoints = _factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .SelectMany(endpoint =>
                endpoint.Metadata.GetOrderedMetadata<AccessPermissionRequirement>().SelectMany(item => item.Permissions)
                    .Concat(endpoint.Metadata.GetOrderedMetadata<AccessSystemPermissionRequirement>().SelectMany(item => item.Permissions))
                    .SelectMany(permission => (endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])
                        .Select(method => new EndpointPermission(method, endpoint.RoutePattern.RawText ?? string.Empty, permission))))
            .ToList();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _factory.Dispose();
    }

    [Test]
    public void Should_only_use_register_permissions_to_register_an_entity()
    {
        var endpoints = _endpoints.Where(item => item.Permission.EndsWith("/register")).ToList();

        Assert.That(endpoints, Is.Not.Empty);

        // an endpoint with a parameter in its route relates to an entity that already exists
        Assert.That(endpoints.Where(item => item.Method != HttpMethods.Post || item.Route.Replace("{version:apiVersion}", string.Empty).Contains('{')), Is.Empty);
    }

    [Test]
    public void Should_accept_manage_permissions_to_register_an_entity()
    {
        var endpoints = _endpoints.Where(item => item.Permission.EndsWith("/register")).ToList();

        Assert.That(endpoints, Is.Not.Empty);
        Assert.That(endpoints.Where(item => !_endpoints.Contains(item with { Permission = item.Permission.Replace("/register", "/manage") })), Is.Empty);
    }

    [TestCase("PATCH", "/identities/{id:Guid}/name", AccessPermissions.Identities.Manage)]
    [TestCase("POST", "/identities/{id:Guid}/alternate-names", AccessPermissions.Identities.Manage)]
    [TestCase("PATCH", "/identities/{id:Guid}/roles/{roleId:Guid}/status", AccessPermissions.Identities.Manage)]
    [TestCase("DELETE", "/identities/{id:Guid}/authenticator", AccessPermissions.Identities.Manage)]
    [TestCase("GET", "/identities/{id:Guid}/password/reset-token", AccessPermissions.Identities.Manage)]
    [TestCase("POST", "/identities/", AccessPermissions.Identities.Register, AccessPermissions.Identities.Manage)]
    [TestCase("PATCH", "/permissions/{id:Guid}/name", AccessPermissions.Permissions.Manage)]
    [TestCase("POST", "/permissions/download", AccessPermissions.Permissions.View)]
    [TestCase("PATCH", "/roles/{id:Guid}/name", AccessPermissions.Roles.Manage)]
    [TestCase("PATCH", "/roles/{id:Guid}/permissions/{permissionId:Guid}/status", AccessPermissions.Roles.Manage)]
    [TestCase("POST", "/roles/file", AccessPermissions.Roles.Register, AccessPermissions.Roles.Manage)]
    [TestCase("POST", "/roles/download", AccessPermissions.Roles.View)]
    public void Should_require_permission(string method, string route, params string[] permissions)
    {
        Assert.That(_endpoints.Where(item => item.Method == method && item.Route.EndsWith($"}}{route}")).Select(item => item.Permission), Is.EqualTo(permissions));
    }
}
