using System.Security.Cryptography;
using Shuttle.Contract;

namespace Shuttle.Access;

/// <summary>
///     Single-use recovery codes: 16 base32 characters (80 random bits), shown as four groups of four.  Only their
///     SHA-256 hashes are stored; the entropy makes a slow hash unnecessary.
/// </summary>
public static class RecoveryCodes
{
    public const int Length = 16;

    public static (List<string> Codes, List<string> Hashes) Generate(IHashingService hashingService, int count)
    {
        Guard.AgainstNull(hashingService);

        var codes = new List<string>();
        var hashes = new List<string>();

        for (var i = 0; i < count; i++)
        {
            var code = Base32.Encode(RandomNumberGenerator.GetBytes(10));

            codes.Add(string.Join('-', code.Chunk(4).Select(item => new string(item))));
            hashes.Add(Hash(hashingService, code));
        }

        return (codes, hashes);
    }

    /// <summary>
    ///     Hashes a normalized code (upper case, without separators).
    /// </summary>
    public static string Hash(IHashingService hashingService, string code)
    {
        return Convert.ToHexString(Guard.AgainstNull(hashingService).Sha256(Guard.AgainstEmpty(code)));
    }
}
