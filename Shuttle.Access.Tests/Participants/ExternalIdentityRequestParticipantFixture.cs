using Shuttle.Recall;
using NUnit.Framework;
using Shuttle.Access.Application;

namespace Shuttle.Access.Tests.Participants;

[TestFixture]
public class ExternalIdentityRequestParticipantFixture
{
    private const string Provider = "GitHub";
    private const string Subject = "12345";

    private static async Task<Guid> RegisterAsync(FixtureEventStore eventStore, FixtureIdKeyRepository idKeyRepository, string name, IdentitySignInMethods signInMethods = IdentitySignInMethods.All, bool link = false)
    {
        var id = Guid.NewGuid();
        var stream = await eventStore.GetAsync(id);
        var identity = stream.Get<Identity>();

        stream.Add(identity.Register(name, "description", [], "registered-by", true, signInMethods));

        await idKeyRepository.AddAsync(id, Identity.Key(name));

        if (link)
        {
            stream.Add(identity.LinkExternalLogin(IdentitySignInMethods.OAuth, Provider, Subject, DateTimeOffset.UtcNow));

            await idKeyRepository.AddAsync(id, new IdentityExternalLogin(IdentitySignInMethods.OAuth, Provider, Subject).Key());
        }

        await eventStore.SaveAsync(stream);

        return id;
    }

    private static async Task<Identity> GetAsync(FixtureEventStore eventStore, Guid id)
    {
        var identity = new Identity();

        (await eventStore.GetAsync(id)).Apply(identity);

        return identity;
    }

    private static async Task<ExternalIdentityRequest> RequestAsync(FixtureEventStore eventStore, FixtureIdKeyRepository idKeyRepository, string name, bool linkByName, string subject = Subject)
    {
        var request = new ExternalIdentityRequest(IdentitySignInMethods.OAuth, Provider, subject, name, linkByName);

        await new ExternalIdentityRequestParticipant(eventStore, idKeyRepository).HandleAsync(request);

        return request;
    }

    [Test]
    public async Task Should_leave_an_unknown_login_unresolved_async()
    {
        var request = await RequestAsync(new(), new(), "someone@example.com", true);

        Assert.That(request.Result, Is.EqualTo(ExternalIdentityRequestResult.Unknown));
    }

    [Test]
    public async Task Should_resolve_a_linked_login_whatever_name_the_provider_reports_async()
    {
        var eventStore = new FixtureEventStore();
        var idKeyRepository = new FixtureIdKeyRepository();

        await RegisterAsync(eventStore, idKeyRepository, "someone@example.com", link: true);

        var request = await RequestAsync(eventStore, idKeyRepository, "renamed@example.com", false);

        Assert.That(request.Result, Is.EqualTo(ExternalIdentityRequestResult.Resolved));
        Assert.That(request.IdentityName, Is.EqualTo("someone@example.com"));
    }

    [Test]
    public async Task Should_link_a_login_by_name_when_the_provider_may_link_by_name_async()
    {
        var eventStore = new FixtureEventStore();
        var idKeyRepository = new FixtureIdKeyRepository();
        var id = await RegisterAsync(eventStore, idKeyRepository, "someone@example.com");

        var request = await RequestAsync(eventStore, idKeyRepository, "someone@example.com", true);

        Assert.That(request.Result, Is.EqualTo(ExternalIdentityRequestResult.Resolved));
        Assert.That((await GetAsync(eventStore, id)).HasExternalLogin(IdentitySignInMethods.OAuth, Provider, Subject), Is.True);
        Assert.That(await idKeyRepository.FindAsync(new IdentityExternalLogin(IdentitySignInMethods.OAuth, Provider, Subject).Key()), Is.EqualTo(id));
    }

    [Test]
    public async Task Should_forbid_a_login_by_name_when_the_provider_may_not_link_by_name_async()
    {
        var eventStore = new FixtureEventStore();
        var idKeyRepository = new FixtureIdKeyRepository();
        var id = await RegisterAsync(eventStore, idKeyRepository, "someone@example.com");

        var request = await RequestAsync(eventStore, idKeyRepository, "someone@example.com", false);

        Assert.That(request.Result, Is.EqualTo(ExternalIdentityRequestResult.Forbidden));
        Assert.That((await GetAsync(eventStore, id)).ExternalLogins, Is.Empty);
    }

    [Test]
    public async Task Should_forbid_another_account_at_the_provider_that_reports_the_same_name_async()
    {
        var eventStore = new FixtureEventStore();
        var idKeyRepository = new FixtureIdKeyRepository();

        await RegisterAsync(eventStore, idKeyRepository, "someone@example.com", link: true);

        var request = await RequestAsync(eventStore, idKeyRepository, "someone@example.com", true, "67890");

        Assert.That(request.Result, Is.EqualTo(ExternalIdentityRequestResult.Forbidden));
    }

    [Test]
    public async Task Should_forbid_an_identity_that_does_not_allow_the_method_async()
    {
        var eventStore = new FixtureEventStore();
        var idKeyRepository = new FixtureIdKeyRepository();

        await RegisterAsync(eventStore, idKeyRepository, "linked@example.com", IdentitySignInMethods.Password | IdentitySignInMethods.OAuth, true);
        await RegisterAsync(eventStore, idKeyRepository, "password@example.com", IdentitySignInMethods.Password);

        Assert.That((await RequestAsync(eventStore, idKeyRepository, "password@example.com", true, "other")).Result, Is.EqualTo(ExternalIdentityRequestResult.Forbidden));

        var openId = new ExternalIdentityRequest(IdentitySignInMethods.OpenId, Provider, Subject, "linked@example.com", true);

        await new ExternalIdentityRequestParticipant(eventStore, idKeyRepository).HandleAsync(openId);

        Assert.That(openId.Result, Is.EqualTo(ExternalIdentityRequestResult.Forbidden));
    }

    [Test]
    public async Task Should_resolve_by_name_without_a_subject_only_when_the_provider_may_link_by_name_async()
    {
        var eventStore = new FixtureEventStore();
        var idKeyRepository = new FixtureIdKeyRepository();

        await RegisterAsync(eventStore, idKeyRepository, "someone@example.com");

        Assert.That((await RequestAsync(eventStore, idKeyRepository, "someone@example.com", true, string.Empty)).Result, Is.EqualTo(ExternalIdentityRequestResult.Resolved));
        Assert.That((await RequestAsync(eventStore, idKeyRepository, "someone@example.com", false, string.Empty)).Result, Is.EqualTo(ExternalIdentityRequestResult.Forbidden));
    }
}
