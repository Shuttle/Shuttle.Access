using Microsoft.Extensions.Hosting;
using Moq;
using NUnit.Framework;
using Shuttle.Access.Hosting;

namespace Shuttle.Access.Tests;

[TestFixture]
public class AccessOptionsEnvironmentValidatorFixture
{
    private static AccessOptionsEnvironmentValidator GetValidator(string environmentName)
    {
        var hostEnvironment = new Mock<IHostEnvironment>();

        hostEnvironment.Setup(m => m.EnvironmentName).Returns(environmentName);

        return new(hostEnvironment.Object);
    }

    [Test]
    public void Should_fail_on_the_default_administrator_password_in_production()
    {
        Assert.That(GetValidator(Environments.Production).Validate(null, new()).Failed, Is.True);
        Assert.That(GetValidator(Environments.Production).Validate(null, new() { SystemAdministratorPassword = string.Empty }).Failed, Is.True);
    }

    [Test]
    public void Should_succeed_on_a_non_default_administrator_password_in_production()
    {
        Assert.That(GetValidator(Environments.Production).Validate(null, new() { SystemAdministratorPassword = "a-strong-secret" }).Succeeded, Is.True);
    }

    [Test]
    public void Should_allow_the_default_administrator_password_outside_production()
    {
        Assert.That(GetValidator(Environments.Development).Validate(null, new()).Succeeded, Is.True);
    }
}
