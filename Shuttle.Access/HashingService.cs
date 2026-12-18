using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Shuttle.Contract;

namespace Shuttle.Access;

/// <summary>
///     SHA-256 hashing for high-entropy values (session tokens) and PBKDF2-HMAC-SHA512 hashing for passwords.
/// </summary>
/// <remarks>
///     Layout of a version 1 password hash (53 bytes):
///     <code>
///     [0]      format version (0x01 = PBKDF2-HMAC-SHA512)
///     [1..4]   iteration count (big-endian uint32)
///     [5..20]  salt (16 bytes)
///     [21..52] derived key (32 bytes)
///     </code>
///     A value of exactly 32 bytes is a legacy, unsalted SHA-256 hash.
/// </remarks>
public class HashingService(IOptions<AccessOptions>? accessOptions = null) : IHashingService
{
    private const byte FormatVersion1 = 0x01;
    private const int SaltLength = 16;
    private const int KeyLength = 32;
    private const int HeaderLength = 1 + sizeof(uint);
    private const int Version1Length = HeaderLength + SaltLength + KeyLength;
    private const int LegacySha256Length = 32;

    public byte[] HashPassword(string password)
    {
        Guard.AgainstEmpty(password);

        var iterations = GetIterations();
        var result = new byte[Version1Length];

        result[0] = FormatVersion1;
        BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(1, sizeof(uint)), (uint)iterations);
        RandomNumberGenerator.Fill(result.AsSpan(HeaderLength, SaltLength));

        Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            result.AsSpan(HeaderLength, SaltLength),
            result.AsSpan(HeaderLength + SaltLength, KeyLength),
            iterations,
            HashAlgorithmName.SHA512);

        return result;
    }

    public byte[] Sha256(string value)
    {
        return SHA256.HashData(Encoding.UTF8.GetBytes(value));
    }

    public PasswordVerificationResult VerifyPassword(byte[] passwordHash, string password)
    {
        Guard.AgainstNull(passwordHash);

        if (string.IsNullOrEmpty(password))
        {
            return PasswordVerificationResult.Failed;
        }

        if (passwordHash.Length == LegacySha256Length)
        {
            return CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(password)), passwordHash)
                ? PasswordVerificationResult.SuccessRehashNeeded
                : PasswordVerificationResult.Failed;
        }

        if (passwordHash.Length != Version1Length || passwordHash[0] != FormatVersion1)
        {
            return PasswordVerificationResult.Failed;
        }

        var iterations = BinaryPrimitives.ReadUInt32BigEndian(passwordHash.AsSpan(1, sizeof(uint)));

        if (iterations is 0 or > int.MaxValue)
        {
            return PasswordVerificationResult.Failed;
        }

        Span<byte> derived = stackalloc byte[KeyLength];

        Rfc2898DeriveBytes.Pbkdf2(
            Encoding.UTF8.GetBytes(password),
            passwordHash.AsSpan(HeaderLength, SaltLength),
            derived,
            (int)iterations,
            HashAlgorithmName.SHA512);

        if (!CryptographicOperations.FixedTimeEquals(derived, passwordHash.AsSpan(HeaderLength + SaltLength, KeyLength)))
        {
            return PasswordVerificationResult.Failed;
        }

        return iterations < GetIterations()
            ? PasswordVerificationResult.SuccessRehashNeeded
            : PasswordVerificationResult.Success;
    }

    private int GetIterations()
    {
        // the options are optional so that the service may be created directly where only `Sha256` is used
        return accessOptions?.Value.PasswordHashIterations ?? new AccessOptions().PasswordHashIterations;
    }
}
