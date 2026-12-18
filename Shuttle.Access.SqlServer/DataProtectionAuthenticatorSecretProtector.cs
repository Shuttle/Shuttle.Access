using Microsoft.AspNetCore.DataProtection;
using Shuttle.Contract;

namespace Shuttle.Access.SqlServer;

/// <summary>
///     Encrypts authenticator secrets with the ASP.NET Core Data Protection key ring.  Keys are kept after they expire,
///     so a secret stays readable for as long as the key ring is retained.
/// </summary>
public class DataProtectionAuthenticatorSecretProtector(IDataProtectionProvider dataProtectionProvider) : IAuthenticatorSecretProtector
{
    public const string Purpose = "Shuttle.Access.Authenticator.v1";

    private readonly IDataProtector _dataProtector = Guard.AgainstNull(dataProtectionProvider).CreateProtector(Purpose);

    public string Protect(byte[] secret)
    {
        return Convert.ToBase64String(_dataProtector.Protect(Guard.AgainstNull(secret)));
    }

    public byte[] Unprotect(string protectedSecret)
    {
        return _dataProtector.Unprotect(Convert.FromBase64String(Guard.AgainstEmpty(protectedSecret)));
    }
}
