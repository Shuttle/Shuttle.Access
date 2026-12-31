using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using NUnit.Framework;
using Shuttle.Access.AspNetCore;

namespace Shuttle.Access.Tests;

[TestFixture]
public class AccessAuthorizationFixture
{
    private const string Register = "test://items/register";
    private const string Manage = "test://items/manage";
    private const string View = "test://items/view";

    private static readonly Guid SystemTenantId = new AccessOptions().SystemTenantId;
    private static readonly Guid TenantId = Guid.NewGuid();

    private static ISessionContext GetSessionContext(Guid permissionTenantId, params string[] permissions)
    {
        var sessionContext = new Mock<ISessionContext>();

        sessionContext.SetupGet(m => m.IsAuthorized).Returns(true);
        sessionContext.SetupGet(m => m.TenantId).Returns(TenantId);
        sessionContext.SetupGet(m => m.Session).Returns(new Query.Session
        {
            IdentityName = "identity-name",
            Permissions = [.. permissions.Select(name => new Query.Session.SessionPermission { Id = Guid.NewGuid(), Name = name, TenantId = permissionTenantId })]
        });

        return sessionContext.Object;
    }

    private static async Task<bool> IsAllowedAsync(ISessionContext sessionContext, params object[] metadata)
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(new Mock<Microsoft.AspNetCore.Authentication.IAuthenticationService>().Object).BuildServiceProvider()
        };

        context.SetEndpoint(new(null, new(metadata), "endpoint"));

        var allowed = false;

        await new AccessAuthorizationMiddleware(sessionContext, Options.Create(new AccessOptions())).InvokeAsync(context, _ =>
        {
            allowed = true;

            return Task.CompletedTask;
        });

        return allowed;
    }

    private static bool IsAllowed(ISessionContext sessionContext, TypeFilterAttribute attribute)
    {
        var services = new ServiceCollection()
            .AddSingleton(sessionContext)
            .AddSingleton(Options.Create(new AccessOptions()))
            .BuildServiceProvider();

        var context = new AuthorizationFilterContext(new(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()), []);

        ((IAuthorizationFilter)attribute.CreateInstance(services)).OnAuthorization(context);

        return context.Result == null;
    }

    [TestCase(Register, true)]
    [TestCase(Manage, true)]
    [TestCase("test://*", true)]
    [TestCase(View, false)]
    public async Task Should_require_any_permission_async(string permission, bool expected)
    {
        var tenant = GetSessionContext(TenantId, permission);
        var system = GetSessionContext(SystemTenantId, permission);

        Assert.That(await IsAllowedAsync(tenant, new AccessPermissionRequirement(Register, Manage)), Is.EqualTo(expected));
        Assert.That(await IsAllowedAsync(system, new AccessSystemPermissionRequirement(Register, Manage)), Is.EqualTo(expected));
        Assert.That(IsAllowed(tenant, new RequireAnyPermissionAttribute(Register, Manage)), Is.EqualTo(expected));
        Assert.That(IsAllowed(system, new RequireAnySystemPermissionAttribute(Register, Manage)), Is.EqualTo(expected));
    }

    [Test]
    public async Task Should_check_permissions_in_the_relevant_tenant_async()
    {
        var tenant = GetSessionContext(TenantId, Register);
        var system = GetSessionContext(SystemTenantId, Register);

        Assert.That(await IsAllowedAsync(system, new AccessPermissionRequirement(Register, Manage)), Is.False);
        Assert.That(await IsAllowedAsync(tenant, new AccessSystemPermissionRequirement(Register, Manage)), Is.False);
        Assert.That(IsAllowed(system, new RequirePermissionAttribute(Register)), Is.False);
        Assert.That(IsAllowed(tenant, new RequirePermissionAttribute(Register)), Is.True);
        Assert.That(IsAllowed(tenant, new RequireSystemPermissionAttribute(Register)), Is.False);
        Assert.That(IsAllowed(system, new RequireSystemPermissionAttribute(Register)), Is.True);
    }

    [Test]
    public async Task Should_require_every_requirement_async()
    {
        object[] metadata = [new AccessPermissionRequirement(View), new AccessPermissionRequirement(Register, Manage)];

        Assert.That(await IsAllowedAsync(GetSessionContext(TenantId, View), metadata), Is.False);
        Assert.That(await IsAllowedAsync(GetSessionContext(TenantId, Manage), metadata), Is.False);
        Assert.That(await IsAllowedAsync(GetSessionContext(TenantId, View, Manage), metadata), Is.True);

        object[] systemMetadata = [new AccessSystemPermissionRequirement(View), new AccessSystemPermissionRequirement(Register, Manage)];

        Assert.That(await IsAllowedAsync(GetSessionContext(SystemTenantId, View), systemMetadata), Is.False);
        Assert.That(await IsAllowedAsync(GetSessionContext(SystemTenantId, Manage), systemMetadata), Is.False);
        Assert.That(await IsAllowedAsync(GetSessionContext(SystemTenantId, View, Manage), systemMetadata), Is.True);
    }

    [Test]
    public void Should_not_accept_empty_permissions()
    {
        Assert.That(() => new AccessPermissionRequirement(), Throws.Exception);
        Assert.That(() => new AccessPermissionRequirement(Register, string.Empty), Throws.Exception);
        Assert.That(() => new AccessSystemPermissionRequirement(), Throws.Exception);
        Assert.That(() => new AccessSystemPermissionRequirement(Register, string.Empty), Throws.Exception);
    }
}
