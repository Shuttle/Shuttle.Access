using NUnit.Framework;
using Shuttle.Access.Hosting;

namespace Shuttle.Access.Tests;

[TestFixture]
public class IdKeySecretOptionsValidatorFixture
{
    [TestCase("")]
    [TestCase(" ")]
    public void Should_fail_without_a_secret(string secret)
    {
        var result = new IdKeySecretOptionsValidator().Validate(null, new() { IdKeySecret = secret });

        Assert.That(result.Failed, Is.True);
        Assert.That(result.FailureMessage, Does.Contain("Shuttle:Recall:SqlServer:Storage:IdKeySecret"));
    }

    [Test]
    public void Should_succeed_with_a_secret()
    {
        Assert.That(new IdKeySecretOptionsValidator().Validate(null, new() { IdKeySecret = "id-key-secret-options-validator-fixture" }).Succeeded, Is.True);
    }
}
