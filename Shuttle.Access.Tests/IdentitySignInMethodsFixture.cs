using NUnit.Framework;
using Shuttle.Access.Events.Identity.v1;

namespace Shuttle.Access.Tests;

[TestFixture]
public class IdentitySignInMethodsFixture
{
    private static Identity GetIdentity(byte[]? passwordHash = null, IdentitySignInMethods signInMethods = IdentitySignInMethods.All)
    {
        var identity = new Identity();

        identity.Register("name", "description", passwordHash ?? [], "registered-by", true, signInMethods);

        return identity;
    }

    [Test]
    public async Task Should_allow_all_methods_but_password_for_an_identity_registered_before_the_methods_existed_async()
    {
        var eventStore = new FixtureEventStore();
        var id = Guid.NewGuid();
        var stream = await eventStore.GetAsync(id);

        // an event written before `SignInMethods` existed
        stream.Add(new Registered { Name = "name", RegisteredBy = "registered-by", PasswordHash = [1, 2, 3] });

        await eventStore.SaveAsync(stream);

        var identity = new Identity();

        (await eventStore.GetAsync(id)).Apply(identity);

        Assert.That(identity.SignInMethods, Is.EqualTo(IdentitySignInMethods.OAuth | IdentitySignInMethods.OpenId));
        Assert.That(identity.AllowsSignInMethod(IdentitySignInMethods.Password), Is.False);
        Assert.That(identity.VerifyPassword(new HashingService(), "password"), Is.EqualTo(PasswordVerificationResult.Failed));
        Assert.That(identity.AllowsSignInMethod(IdentitySignInMethods.OAuth), Is.True);
        Assert.That(identity.AllowsSignInMethod(IdentitySignInMethods.OpenId), Is.True);
        Assert.That(identity.AllowsSignInMethod(IdentitySignInMethods.None), Is.False);
    }

    [Test]
    public void Should_allow_all_methods_but_password_for_an_identity_registered_without_any()
    {
        var identity = new Identity();

        identity.Register("name", "description", [], "registered-by", true);

        Assert.That(identity.SignInMethods, Is.EqualTo(Identity.DefaultSignInMethods));
        Assert.That(identity.AllowsSignInMethod(IdentitySignInMethods.Password), Is.False);
        Assert.That(() => new Identity().Register("name", "description", [1, 2, 3], "registered-by", true), Throws.TypeOf<DomainException>());
    }

    [Test]
    public void Should_not_register_an_identity_without_a_sign_in_method_or_with_a_password_that_may_not_be_used()
    {
        Assert.That(() => GetIdentity(signInMethods: IdentitySignInMethods.None), Throws.TypeOf<DomainException>());
        Assert.That(() => GetIdentity(signInMethods: (IdentitySignInMethods)8), Throws.TypeOf<DomainException>());
        Assert.That(() => GetIdentity([1, 2, 3], IdentitySignInMethods.OAuth), Throws.TypeOf<DomainException>());
    }

    [Test]
    public void Should_remove_the_authenticator_and_the_password_when_password_sign_in_is_no_longer_allowed()
    {
        var identity = GetIdentity([1, 2, 3]);

        identity.RegisterAuthenticator("protected-secret", ["hash-1"], DateTimeOffset.UtcNow);

        var events = identity.SetSignInMethods(IdentitySignInMethods.OAuth | IdentitySignInMethods.OpenId, DateTimeOffset.UtcNow).ToList();

        Assert.That(events.Select(item => item.GetType()), Is.EqualTo(new[] { typeof(AuthenticatorRemoved), typeof(PasswordRemoved), typeof(SignInMethodsSet) }));
        Assert.That(identity.HasAuthenticator, Is.False);
        Assert.That(identity.HasPassword, Is.False);
        Assert.That(identity.SignInMethods, Is.EqualTo(IdentitySignInMethods.OAuth | IdentitySignInMethods.OpenId));
    }

    [Test]
    public void Should_keep_the_authenticator_and_the_password_while_password_sign_in_is_allowed()
    {
        var identity = GetIdentity([1, 2, 3]);

        identity.RegisterAuthenticator("protected-secret", ["hash-1"], DateTimeOffset.UtcNow);

        var events = identity.SetSignInMethods(IdentitySignInMethods.Password, DateTimeOffset.UtcNow).ToList();

        Assert.That(events.Single(), Is.TypeOf<SignInMethodsSet>());
        Assert.That(identity.HasAuthenticator, Is.True);
        Assert.That(identity.HasPassword, Is.True);
    }

    [Test]
    public void Should_not_register_an_authenticator_or_set_a_password_without_password_sign_in()
    {
        var identity = GetIdentity(signInMethods: IdentitySignInMethods.OAuth);

        Assert.That(() => identity.RegisterAuthenticator("protected-secret", ["hash-1"], DateTimeOffset.UtcNow), Throws.TypeOf<DomainException>());
        Assert.That(() => identity.SetPassword([1, 2, 3]), Throws.TypeOf<DomainException>());
        Assert.That(() => identity.RegisterPasswordResetToken(), Throws.TypeOf<DomainException>());
    }

    [Test]
    public void Should_not_set_the_sign_in_methods_to_none()
    {
        var identity = GetIdentity();

        Assert.That(() => identity.SetSignInMethods(IdentitySignInMethods.None, DateTimeOffset.UtcNow), Throws.TypeOf<DomainException>());
    }

    [Test]
    public void Should_record_unchanged_sign_in_methods()
    {
        var identity = GetIdentity();

        var events = identity.SetSignInMethods(IdentitySignInMethods.All, DateTimeOffset.UtcNow).ToList();

        Assert.That(events, Has.Count.EqualTo(1));
        Assert.That(events[0], Is.TypeOf<SignInMethodsSet>().And.Property(nameof(SignInMethodsSet.SignInMethods)).EqualTo(IdentitySignInMethods.All));
    }

    [Test]
    public void Should_link_and_unlink_an_external_login()
    {
        var identity = GetIdentity();

        identity.LinkExternalLogin(IdentitySignInMethods.OAuth, "GitHub", "12345", DateTimeOffset.UtcNow);

        Assert.That(identity.HasExternalLogin(IdentitySignInMethods.OAuth, "github", "12345"), Is.True);
        Assert.That(identity.HasExternalLogin(IdentitySignInMethods.OpenId, "GitHub", "12345"), Is.False);
        Assert.That(identity.HasOtherExternalLogin(IdentitySignInMethods.OAuth, "GitHub", "67890"), Is.True);

        // one account per provider
        Assert.That(() => identity.LinkExternalLogin(IdentitySignInMethods.OAuth, "GitHub", "67890", DateTimeOffset.UtcNow), Throws.TypeOf<DomainException>());
        Assert.That(() => identity.LinkExternalLogin(IdentitySignInMethods.OAuth, "GitHub", "12345", DateTimeOffset.UtcNow), Throws.TypeOf<DomainException>());
        Assert.That(() => identity.LinkExternalLogin(IdentitySignInMethods.Password, "GitHub", "12345", DateTimeOffset.UtcNow), Throws.TypeOf<ArgumentException>());

        identity.UnlinkExternalLogin(IdentitySignInMethods.OAuth, "GitHub", "12345");

        Assert.That(identity.ExternalLogins, Is.Empty);
        Assert.That(() => identity.UnlinkExternalLogin(IdentitySignInMethods.OAuth, "GitHub", "12345"), Throws.TypeOf<InvalidOperationException>());
    }

    [Test]
    public void Should_key_an_external_login_within_the_length_of_a_unique_key()
    {
        var key = new IdentityExternalLogin(IdentitySignInMethods.OpenId, $"https://{new string('a', 400)}.example.com", new string('s', 255)).Key();

        Assert.That(key.Length, Is.LessThanOrEqualTo(450));
        Assert.That(new IdentityExternalLogin(IdentitySignInMethods.OpenId, "HTTPS://Issuer", "sub").Key(), Is.EqualTo(new IdentityExternalLogin(IdentitySignInMethods.OpenId, "https://issuer", "sub").Key()));
        Assert.That(new IdentityExternalLogin(IdentitySignInMethods.OpenId, "https://issuer", "sub").Key(), Is.Not.EqualTo(new IdentityExternalLogin(IdentitySignInMethods.OAuth, "https://issuer", "sub").Key()));
    }
}
