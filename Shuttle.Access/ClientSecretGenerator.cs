using System.Security.Cryptography;

namespace Shuttle.Access;

/// <summary>
///     Generates 256-bit random client secrets, base64url encoded (43 characters).
/// </summary>
public class ClientSecretGenerator : IClientSecretGenerator
{
    public string Generate()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }
}
