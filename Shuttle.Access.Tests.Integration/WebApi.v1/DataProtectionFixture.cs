using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Shuttle.Access.SqlServer;
using Shuttle.Access.WebApi;

namespace Shuttle.Access.Tests.Integration.WebApi.v1;

public class DataProtectionFixture
{
    [Test]
    public async Task Should_persist_the_key_ring_to_the_database_async()
    {
        await using var factory = ClientCredentialsFixture.GetFactory(configureBuilder: builder =>
        {
            builder.UseSetting("Shuttle:Access:AuthorizationServer:DataProtection:PersistKeysToDatabase", "true");
        });

        // the sign-in page issues an antiforgery token, which creates the first key
        var response = await factory.CreateClient().GetAsync(AuthorizationServerDefaults.SignInPath);

        Assert.That(response.IsSuccessStatusCode, Is.True, await response.Content.ReadAsStringAsync());

        using var scope = factory.Services.CreateScope();

        Assert.That(scope.ServiceProvider.GetRequiredService<AccessDbContext>().DataProtectionKeys.Count(), Is.EqualTo(1));
    }
}
