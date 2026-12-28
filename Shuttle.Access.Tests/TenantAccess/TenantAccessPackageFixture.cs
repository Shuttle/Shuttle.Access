using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using Shuttle.Access.AspNetCore;
using Shuttle.Access.RestClient;
using Shuttle.Access.SqlServer;
using Shuttle.Access.TenantAccess;
using Contracts = Shuttle.Access.WebApi.Contracts.v1;

namespace Shuttle.Access.Tests.TenantAccess;

/// <summary>
///     An application that uses the package, over HTTP, against the actual endpoints of Shuttle.Access.
/// </summary>
[TestFixture(TenantAccessMode.Enforced)]
[TestFixture(TenantAccessMode.LogOnly)]
public class TenantAccessPackageFixture(TenantAccessMode mode) : TenantAccessEndpointFixtureBase
{
    private static readonly Employee Jane = new(Guid.NewGuid(), TenantId, "Jane Smith");
    private static readonly Employee Other = new(Guid.NewGuid(), OtherTenantId, "Other");
    private static readonly Employee[] AllEmployees = [Jane, Other];

    private WebApplication _application = null!;
    private HttpClient _client = null!;
    private Query.Session _session = null!;
    private Guid _sessionTenantId;
    private bool _areRecordsAvailable;
    private bool _isGrantRequired;
    private bool _isShuttleAccessAvailable;
    private int _changes;
    private Guid? _tenantAccessGrantId;

    private bool IsEnforced => mode == TenantAccessMode.Enforced;

    [SetUp]
    public async Task SetUpApplication()
    {
        _areRecordsAvailable = true;
        _changes = 0;
        _isGrantRequired = true;
        _isShuttleAccessAvailable = true;
        _tenantAccessGrantId = null;

        SignIn(SupportId, "support", SystemTenantId);

        var builder = WebApplication.CreateSlimBuilder();

        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services
            .AddScoped<ISessionContext>(_ => new SessionContext { Session = _session, TenantId = _sessionTenantId })
            .AddScoped<IAccessClient>(_ => new AccessClient(new(new RecordsHandler(() => _areRecordsAvailable)) { BaseAddress = new(_isShuttleAccessAvailable ? App.Urls.First() : "http://127.0.0.1:1"), DefaultRequestHeaders = { Authorization = new("Fixture", "application") } }))
            .AddSingleton<Func<bool>>(() => _isGrantRequired)
            .AddTenantAccess(options =>
            {
                options.Application = "sample";
                options.Scopes =
                [
                    new() { Name = Employees, Description = "Employees", IsWriteAvailable = true },
                    new() { Name = Audit, Description = "Audit" }
                ];
                options.Mode = mode;
                options.IgnoredFilterNames.Add(nameof(Specification.PrincipalName));
            })
            .UseGrantPolicy<FixtureGrantPolicy>();

        // the scopes are registered by the base class, and the event store does not allow concurrent use
        builder.Services.Remove(builder.Services.Single(item => item.ImplementationType == typeof(TenantAccessRegistrationHostedService)));

        _application = builder.Build();

        _application.MapPost("/employees/search", PostSearch).WithTags("Employees").RequireTenantAccess(Employees, TenantAccessType.Read);
        _application.MapGet("/employees", GetAll).WithTags("Employees").RequireTenantAccess(Employees, TenantAccessType.Read);
        _application.MapGet("/employees/{id:guid}", GetEmployee).WithTags("Employees").RequireTenantAccess(Employees, TenantAccessType.Read);
        _application.MapGet("/employees/{id:guid}/file", GetFile).WithTags("Employees").RequireTenantAccess(Employees, TenantAccessType.Read);
        _application.MapPut("/employees/{id:guid}", Put).WithTags("Employees").RequireTenantAccess(Employees, TenantAccessType.Write);
        _application.MapDelete("/employees/{id:guid}", Delete).WithTags("Employees").RequireTenantAccess(Employees, TenantAccessType.Prohibited);
        _application.MapPost("/employees/promote", PostPromote).WithTags("Employees").RequireTenantAccess(Employees, TenantAccessType.Write);
        _application.MapGet("/undeclared/{id:guid}", GetEmployee);
        _application.MapGet("/exempt/{id:guid}", GetEmployee).ExemptFromTenantAccess();
        _application.MapGet("/tenants/{id:guid}", GetTenant).WithTags("Tenants").LogTenantAccess(TenantAccessType.Read, context => ValueTask.FromResult<IEnumerable<Guid>>([context.GetArgument<Guid>(0)]));

        await _application.StartAsync();

        _client = new() { BaseAddress = new(_application.Urls.First()) };
    }

    [TearDown]
    public async Task TearDownApplication()
    {
        _client.Dispose();

        await _application.DisposeAsync();
    }

    private void SignIn(Guid identityId, string name, Guid tenantId)
    {
        _session = new() { Id = Guid.NewGuid(), IdentityId = identityId, IdentityName = name };
        _sessionTenantId = tenantId;
    }

    private static async Task<IResult> PostSearch(ITenantAccessResolver tenantAccessResolver, Specification model, CancellationToken cancellationToken)
    {
        var tenantId = await tenantAccessResolver.ResolveTenantIdAsync(model.TenantId, cancellationToken);

        return Results.Ok(AllEmployees.Where(item => item.TenantId == tenantId).ToList());
    }

    // over all tenants, and asks for each record
    private static async Task<List<Employee>> GetAll(ITenantAccessResolver tenantAccessResolver, CancellationToken cancellationToken)
    {
        var result = new List<Employee>();

        foreach (var employee in AllEmployees.Concat(AllEmployees))
        {
            if (await tenantAccessResolver.CanAccessAsync(employee.TenantId, cancellationToken))
            {
                result.Add(employee);
            }
        }

        return result;
    }

    private async Task<IResult> GetEmployee(ITenantAccessResolver tenantAccessResolver, ITenantAccessService tenantAccessService, Guid id, CancellationToken cancellationToken)
    {
        var employee = AllEmployees.Single(item => item.Id == id);
        var canAccess = await tenantAccessResolver.CanAccessAsync(employee.TenantId, cancellationToken);

        _tenantAccessGrantId = tenantAccessService.TenantAccessGrantId;

        return canAccess ? Results.Ok(employee) : Results.NotFound();
    }

    private static async Task<IResult> GetFile(ITenantAccessResolver tenantAccessResolver, Guid id, CancellationToken cancellationToken)
    {
        return await tenantAccessResolver.CanAccessAsync(AllEmployees.Single(item => item.Id == id).TenantId, cancellationToken) ? Results.File("file"u8.ToArray()) : Results.NotFound();
    }

    private async Task<IResult> Put(ITenantAccessResolver tenantAccessResolver, Guid id, CancellationToken cancellationToken)
    {
        if (!await tenantAccessResolver.CanAccessAsync(AllEmployees.Single(item => item.Id == id).TenantId, cancellationToken))
        {
            return Results.NotFound();
        }

        _changes++;

        return Results.Ok(new { Id = id });
    }

    private async Task<IResult> Delete(ITenantAccessResolver tenantAccessResolver, Guid id, CancellationToken cancellationToken)
    {
        return await Put(tenantAccessResolver, id, cancellationToken);
    }

    private static async Task<IResult> PostPromote(ITenantAccessResolver tenantAccessResolver, ITenantAccessService tenantAccessService, CancellationToken cancellationToken)
    {
        tenantAccessService.Prohibit();

        return await tenantAccessResolver.CanAccessAsync(TenantId, cancellationToken) ? Results.Ok() : Results.NotFound();
    }

    private static IResult GetTenant(Guid id)
    {
        return Results.Ok(new { Id = id });
    }

    private async Task<Guid> GrantAsync(string scope = Employees, Guid? tenantId = null, bool isWriteAllowed = false)
    {
        var response = await GetClient("application").GrantAsync(Get<Contracts.GrantTenantAccess>(tenantId == OtherTenantId ? OtherAdministratorId : AdministratorId, tenantId, scope, isWriteAllowed));

        AssertStatus(response, HttpStatusCode.OK);

        return response.Content!.Id;
    }

    private async Task<List<Contracts.TenantAccessLog>> GetEntriesAsync()
    {
        var response = await GetClient("application").SearchLogAsync(new());

        AssertStatus(response, HttpStatusCode.OK);

        return response.Content!;
    }

    private async Task<HttpStatusCode> SearchAsync(Guid? tenantId)
    {
        return (await _client.PostAsJsonAsync("employees/search", new { TenantId = tenantId })).StatusCode;
    }

    private async Task<HttpStatusCode> GetStatusAsync(string path)
    {
        return (await _client.GetAsync(path)).StatusCode;
    }

    private HttpStatusCode IfEnforced(HttpStatusCode statusCode)
    {
        return IsEnforced ? statusCode : HttpStatusCode.OK;
    }

    [Test]
    public async Task Should_allow_and_log_access_with_a_grant_async()
    {
        var id = await GrantAsync();

        Assert.That(await SearchAsync(TenantId), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await GetStatusAsync($"employees/{Jane.Id}"), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(_tenantAccessGrantId, Is.EqualTo(id));
        Assert.That(await GetStatusAsync($"employees/{Jane.Id}/file"), Is.EqualTo(HttpStatusCode.OK));

        var entries = await GetEntriesAsync();

        Assert.That(entries.Select(item => item.Operation), Is.EquivalentTo(new[] { "Employees.Search", "Employees.GetEmployee", "Employees.GetFile" }));

        foreach (var entry in entries)
        {
            Assert.That(entry.TenantId, Is.EqualTo(TenantId));
            Assert.That(entry.TenantAccessGrantId, Is.EqualTo(id));
            Assert.That(entry.IdentityId, Is.EqualTo(SupportId));
            Assert.That(entry.Scope, Is.EqualTo(Employees));
            Assert.That(entry.OutcomeName, Is.EqualTo(nameof(TenantAccessOutcome.Allowed)));
            Assert.That(entry.RecordIds, Is.EqualTo(new[] { Jane.Id }));
        }
    }

    [TestCase("none")]
    [TestCase("scope")]
    [TestCase("tenant")]
    [TestCase("expired")]
    [TestCase("revoked")]
    public async Task Should_require_an_active_grant_for_the_tenant_and_scope_async(string reason)
    {
        switch (reason)
        {
            case "scope":
            {
                await GrantAsync(Audit);
                break;
            }
            case "tenant":
            {
                await GrantAsync(tenantId: OtherTenantId);
                break;
            }
            case "expired":
            {
                await GrantAsync();
                Clock.Advance(TimeSpan.FromHours(24));
                break;
            }
            case "revoked":
            {
                var id = await GrantAsync();

                Assert.That(await SearchAsync(TenantId), Is.EqualTo(HttpStatusCode.OK));

                AssertStatus(await GetClient("application").RevokeAsync(id, By(AdministratorId)), HttpStatusCode.OK);

                Clock.Advance(TimeSpan.FromSeconds(1));
                break;
            }
        }

        Assert.That(await SearchAsync(TenantId), Is.EqualTo(IfEnforced(HttpStatusCode.Forbidden)));
        Assert.That(await GetStatusAsync($"employees/{Jane.Id}"), Is.EqualTo(IfEnforced(HttpStatusCode.NotFound)));

        var expected = IsEnforced ? TenantAccessOutcome.Denied : TenantAccessOutcome.AllowedWithoutGrant;

        Assert.That((await GetEntriesAsync()).Count(item => item.Outcome == (int)expected), Is.EqualTo(2));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Should_only_allow_changes_with_write_access_async(bool isWriteAllowed)
    {
        await GrantAsync(isWriteAllowed: isWriteAllowed);

        var response = await _client.PutAsJsonAsync($"employees/{Jane.Id}", new { });
        var isAllowed = isWriteAllowed || !IsEnforced;

        Assert.That(response.StatusCode, Is.EqualTo(isAllowed ? HttpStatusCode.OK : HttpStatusCode.NotFound));
        Assert.That(_changes, Is.EqualTo(isAllowed ? 1 : 0));

        var entry = (await GetEntriesAsync()).Single();

        Assert.That(entry.Operation, Is.EqualTo("Employees.Update"));
        Assert.That(entry.IsWrite, Is.True);
    }

    [Test]
    public async Task Should_not_involve_shuttle_access_for_the_own_tenant_async()
    {
        _isShuttleAccessAvailable = false;

        // the requested tenant is ignored for anyone outside the system tenant
        foreach (var requestedTenantId in new Guid?[] { null, TenantId, OtherTenantId })
        {
            SignIn(AdministratorId, "administrator", TenantId);

            var response = await _client.PostAsJsonAsync("employees/search", new { TenantId = requestedTenantId });

            Assert.That((await response.Content.ReadFromJsonAsync<List<Employee>>())!.Single(), Is.EqualTo(Jane));
        }

        Assert.That(await GetStatusAsync($"employees/{Jane.Id}"), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await GetStatusAsync($"employees/{Other.Id}"), Is.EqualTo(HttpStatusCode.NotFound));

        SignIn(SupportId, "support", SystemTenantId);

        Assert.That(await SearchAsync(null), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await SearchAsync(Guid.Empty), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await SearchAsync(SystemTenantId), Is.EqualTo(HttpStatusCode.OK));

        Assert.That(await GetEntriesAsync(), Is.Empty);
    }

    [Test]
    public async Task Should_not_give_anything_without_a_session_async()
    {
        _session = Query.Session.Empty;
        _sessionTenantId = Guid.Empty;

        Assert.That(await GetStatusAsync($"employees/{Jane.Id}"), Is.EqualTo(HttpStatusCode.NotFound));

        // a tenant that was only claimed
        _sessionTenantId = TenantId;

        Assert.That(await GetStatusAsync($"employees/{Jane.Id}"), Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task Should_log_the_names_of_the_filters_only_async()
    {
        await GrantAsync();

        await _client.PostAsJsonAsync("employees/search", new { TenantId, NameMatch = "Jane Smith", ShouldIncludeInactive = true, Ids = Array.Empty<Guid>(), Statuses = new[] { 1 }, MaximumRows = 5, PageNumber = 2, PrincipalName = "support" });

        var entry = (await GetEntriesAsync()).Single();

        Assert.That(entry.FilterNames, Is.EquivalentTo(new[] { "NameMatch", "ShouldIncludeInactive", "Statuses" }));
        Assert.That(JsonSerializer.Serialize(entry), Does.Not.Contain("Jane"));
    }

    [Test]
    public async Task Should_refuse_access_when_there_is_no_decision_async()
    {
        await GrantAsync(isWriteAllowed: true);

        _isShuttleAccessAvailable = false;

        await AssertUnavailableAsync();

        // also when the decision cannot be logged
        _isShuttleAccessAvailable = true;
        IsLogFailing = true;

        await AssertUnavailableAsync();

        return;

        async Task AssertUnavailableAsync()
        {
            Assert.That(await SearchAsync(TenantId), Is.EqualTo(HttpStatusCode.ServiceUnavailable));
            Assert.That(await GetStatusAsync($"employees/{Jane.Id}"), Is.EqualTo(HttpStatusCode.ServiceUnavailable));
            Assert.That((await _client.PutAsJsonAsync($"employees/{Jane.Id}", new { })).StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
            Assert.That(await GetStatusAsync($"tenants/{TenantId}"), Is.EqualTo(HttpStatusCode.ServiceUnavailable));
            Assert.That(_changes, Is.Zero);
        }
    }

    [Test]
    public async Task Should_not_return_records_that_cannot_be_logged_async()
    {
        await GrantAsync(isWriteAllowed: true);

        _areRecordsAvailable = false;

        var response = await _client.PostAsJsonAsync("employees/search", new { TenantId });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        Assert.That(await response.Content.ReadAsStringAsync(), Does.Not.Contain("Jane"));

        // the decision has been logged
        Assert.That((await GetEntriesAsync()).Single().RecordCount, Is.Null.Or.Zero);
    }

    [Test]
    public async Task Should_decide_once_for_each_tenant_and_request_async()
    {
        await GrantAsync();
        await GrantAsync(tenantId: OtherTenantId);

        Assert.That(await GetStatusAsync("employees"), Is.EqualTo(HttpStatusCode.OK));

        var entries = await GetEntriesAsync();

        // each tenant only sees its own records
        Assert.That(entries.Select(item => (item.TenantId, item.RecordIds!.Single())), Is.EquivalentTo(new[] { (TenantId, Jane.Id), (OtherTenantId, Other.Id) }));

        // a decision is not kept for the next request
        await GetStatusAsync("employees");

        Assert.That(await GetEntriesAsync(), Has.Count.EqualTo(4));
    }

    [Test]
    public async Task Should_never_allow_what_is_prohibited_when_enforced_async()
    {
        await GrantAsync(isWriteAllowed: true);

        _isGrantRequired = false;

        Assert.That((await _client.DeleteAsync($"employees/{Jane.Id}")).StatusCode, Is.EqualTo(IfEnforced(HttpStatusCode.NotFound)));
        Assert.That((await _client.PostAsync("employees/promote", null)).StatusCode, Is.EqualTo(IfEnforced(HttpStatusCode.NotFound)));
        Assert.That(await GetStatusAsync($"undeclared/{Jane.Id}"), Is.EqualTo(IfEnforced(HttpStatusCode.NotFound)));

        Assert.That((await GetEntriesAsync()).Select(item => item.Operation), Is.EquivalentTo(new[] { "Employees.Delete", "Employees.Promote", "Undeclared" }));
    }

    [Test]
    public async Task Should_only_log_the_access_when_the_policy_requires_no_grant_async()
    {
        _isGrantRequired = false;

        Assert.That(await SearchAsync(TenantId), Is.EqualTo(HttpStatusCode.OK));

        var entry = (await GetEntriesAsync()).Single();

        Assert.That(entry.OutcomeName, Is.EqualTo(nameof(TenantAccessOutcome.Allowed)));
        Assert.That(entry.TenantAccessGrantId, Is.Null);
    }

    [Test]
    public async Task Should_log_what_needs_no_grant_and_leave_out_what_is_exempt_async()
    {
        Assert.That(await GetStatusAsync($"exempt/{Jane.Id}"), Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await GetEntriesAsync(), Is.Empty);

        Assert.That(await GetStatusAsync($"tenants/{TenantId}"), Is.EqualTo(HttpStatusCode.OK));

        var entry = (await GetEntriesAsync()).Single();

        Assert.That(entry.Operation, Is.EqualTo("Tenants.GetTenant"));
        Assert.That(entry.Scope, Is.Null);
        Assert.That(entry.RecordIds, Is.EqualTo(new[] { TenantId }));
    }

    [Test]
    public async Task Should_register_the_scopes_when_the_application_starts_async()
    {
        var builder = WebApplication.CreateSlimBuilder();

        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services
            .AddScoped<IAccessClient>(_ => new AccessClient(new() { BaseAddress = new(App.Urls.First()), DefaultRequestHeaders = { Authorization = new("Fixture", "application") } }))
            .AddTenantAccess(options =>
            {
                options.Application = "registration";
                options.Scopes = [new() { Name = "registration://area", Description = "Area" }];
            });

        await using var application = builder.Build();

        await application.StartAsync();

        Assert.That(IsRegistered, Is.True.After(10000, 50));

        return;

        bool IsRegistered()
        {
            using var scope = App.Services.CreateScope();

            return scope.ServiceProvider.GetRequiredService<AccessDbContext>().TenantAccessScopes.Any(item => item.Name == "registration://area");
        }
    }

    public record Employee(Guid Id, Guid TenantId, string Name);

    public class Specification
    {
        public List<Guid> Ids { get; set; } = [];
        public List<int> Statuses { get; set; } = [];
        public Guid? TenantId { get; set; }
        public string NameMatch { get; set; } = string.Empty;
        public string PrincipalName { get; set; } = string.Empty;
        public bool ShouldIncludeInactive { get; set; }
        public int MaximumRows { get; set; }
        public int PageNumber { get; set; } = 1;
    }

    // only the records cannot be logged
    private class RecordsHandler(Func<bool> isAvailable) : DelegatingHandler(new HttpClientHandler())
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return isAvailable() || !request.RequestUri!.AbsolutePath.EndsWith("/records")
                ? await base.SendAsync(request, cancellationToken)
                : new(HttpStatusCode.InternalServerError) { RequestMessage = request };
        }
    }

    private class FixtureGrantPolicy(Func<bool> isGrantRequired) : ITenantAccessGrantPolicy
    {
        public Task<bool> IsGrantRequiredAsync(Guid tenantId, string scope, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(isGrantRequired());
        }
    }
}
