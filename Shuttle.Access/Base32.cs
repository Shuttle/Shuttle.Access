using System.Text;
using Shuttle.Contract;

namespace Shuttle.Access;

/// <summary>
///     RFC 4648 base32 without padding, the encoding authenticator apps expect for the shared secret.
/// </summary>
public static class Base32
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string Encode(byte[] value)
    {
        Guard.AgainstNull(value);

        var result = new StringBuilder((value.Length * 8 + 4) / 5);
        var buffer = 0;
        var bits = 0;

        foreach (var item in value)
        {
            buffer = (buffer << 8) | item;
            bits += 8;

            while (bits >= 5)
            {
                result.Append(Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }

        if (bits > 0)
        {
            result.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        }

        return result.ToString();
    }
}
