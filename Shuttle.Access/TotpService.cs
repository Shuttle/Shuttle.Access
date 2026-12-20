using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Shuttle.Contract;

namespace Shuttle.Access;

public class TotpService(IOptions<AccessOptions> accessOptions, TimeProvider? timeProvider = null) : ITotpService
{
    public const int Digits = 6;
    public const int TimeStepSeconds = 30;

    private readonly int _tolerance = Guard.AgainstNull(Guard.AgainstNull(accessOptions).Value).Mfa.TimeStepTolerance;
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public string GetCode(byte[] secret, long timeStep)
    {
        Guard.AgainstNull(secret);

        Span<byte> counter = stackalloc byte[8];

        BinaryPrimitives.WriteInt64BigEndian(counter, timeStep);

        Span<byte> hash = stackalloc byte[20];

        HMACSHA1.HashData(secret, counter, hash);

        var offset = hash[^1] & 0x0f;
        var value = (BinaryPrimitives.ReadInt32BigEndian(hash.Slice(offset, 4)) & 0x7fffffff) % 1_000_000;

        return value.ToString("D6");
    }

    public long GetTimeStep(DateTimeOffset at)
    {
        return at.ToUnixTimeSeconds() / TimeStepSeconds;
    }

    public long? Verify(byte[] secret, string code, long lastUsedTimeStep)
    {
        Guard.AgainstNull(secret);

        if (string.IsNullOrWhiteSpace(code) || code.Length != Digits || !code.All(char.IsAsciiDigit))
        {
            return null;
        }

        var current = GetTimeStep(_timeProvider.GetUtcNow());
        var expected = Encoding.ASCII.GetBytes(code);
        long? match = null;

        // every candidate is compared, so that the time taken does not reveal which one matched
        for (var timeStep = current - _tolerance; timeStep <= current + _tolerance; timeStep++)
        {
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(GetCode(secret, timeStep)), expected) && timeStep > lastUsedTimeStep)
            {
                match ??= timeStep;
            }
        }

        return match;
    }
}
