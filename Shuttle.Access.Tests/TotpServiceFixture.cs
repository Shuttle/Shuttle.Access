using System.Text;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace Shuttle.Access.Tests;

[TestFixture]
public class TotpServiceFixture
{
    private static readonly byte[] Secret = Encoding.ASCII.GetBytes("12345678901234567890");

    private class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return now;
        }
    }

    [Test]
    [TestCase(59L, "287082")]
    [TestCase(1111111109L, "081804")]
    [TestCase(1234567890L, "005924")]
    [TestCase(2000000000L, "279037")]
    public void Should_match_the_rfc_6238_test_vectors(long unixTime, string expected)
    {
        // RFC 6238, appendix B (SHA-1), truncated to 6 digits
        var service = new TotpService(Options.Create(new AccessOptions()));

        Assert.That(service.GetCode(Secret, service.GetTimeStep(DateTimeOffset.FromUnixTimeSeconds(unixTime))), Is.EqualTo(expected));
    }

    [Test]
    public void Should_accept_codes_within_the_tolerance_only_and_after_the_last_used_time_step()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_234_567_890);
        var service = new TotpService(Options.Create(new AccessOptions()), new FixedTimeProvider(now));
        var current = service.GetTimeStep(now);

        Assert.That(service.Verify(Secret, service.GetCode(Secret, current), 0), Is.EqualTo(current));
        Assert.That(service.Verify(Secret, service.GetCode(Secret, current - 1), 0), Is.EqualTo(current - 1));
        Assert.That(service.Verify(Secret, service.GetCode(Secret, current + 1), 0), Is.EqualTo(current + 1));
        Assert.That(service.Verify(Secret, service.GetCode(Secret, current - 2), 0), Is.Null);
        Assert.That(service.Verify(Secret, service.GetCode(Secret, current), current), Is.Null, "Already used.");
        Assert.That(service.Verify(Secret, "12345", 0), Is.Null);
    }

    [Test]
    public void Should_encode_base32()
    {
        // RFC 4648, section 10 (without padding)
        Assert.That(Base32.Encode("foobar"u8.ToArray()), Is.EqualTo("MZXW6YTBOI"));
        Assert.That(Base32.Encode(Secret), Is.EqualTo("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ"));
    }
}
