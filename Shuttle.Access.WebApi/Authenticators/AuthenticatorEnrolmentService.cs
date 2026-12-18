using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using QRCoder;
using Shuttle.Contract;

namespace Shuttle.Access.WebApi;

public class AuthenticatorEnrolmentService(IOptions<AccessOptions> accessOptions, ITotpService totpService, IDataProtectionProvider dataProtectionProvider) : IAuthenticatorEnrolmentService
{
    public const string Purpose = "Shuttle.Access.AuthenticatorSetup.v1";

    private static readonly TimeSpan SetupLifetime = TimeSpan.FromMinutes(10);

    private readonly ITimeLimitedDataProtector _dataProtector = Guard.AgainstNull(dataProtectionProvider).CreateProtector(Purpose).ToTimeLimitedDataProtector();

    public Contracts.v1.AuthenticatorSetup Begin(string accountName)
    {
        Guard.AgainstEmpty(accountName);

        // 160 bits, the HMAC-SHA1 key length recommended by RFC 4226
        var secret = RandomNumberGenerator.GetBytes(20);

        return GetSetup(accountName, secret, _dataProtector.Protect($"{accountName}\n{Convert.ToBase64String(secret)}", SetupLifetime));
    }

    public (byte[] Secret, long TimeStep)? Complete(string setupToken, string accountName, string code)
    {
        var secret = Read(setupToken, accountName);

        if (secret == null)
        {
            return null;
        }

        var timeStep = totpService.Verify(secret, new string((code ?? string.Empty).Where(char.IsAsciiDigit).ToArray()), 0);

        return timeStep.HasValue ? (secret, timeStep.Value) : null;
    }

    public Contracts.v1.AuthenticatorSetup? Resume(string setupToken, string accountName)
    {
        var secret = Read(setupToken, accountName);

        return secret == null ? null : GetSetup(accountName, secret, setupToken);
    }

    private Contracts.v1.AuthenticatorSetup GetSetup(string accountName, byte[] secret, string setupToken)
    {
        var issuer = accessOptions.Value.Mfa.Issuer;
        var encodedSecret = Base32.Encode(secret);

        // https://github.com/google/google-authenticator/wiki/Key-Uri-Format
        var uri = $"otpauth://totp/{Uri.EscapeDataString(issuer)}:{Uri.EscapeDataString(accountName)}?secret={encodedSecret}&issuer={Uri.EscapeDataString(issuer)}&algorithm=SHA1&digits={TotpService.Digits}&period={TotpService.TimeStepSeconds}";

        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(uri, QRCodeGenerator.ECCLevel.M);

        return new()
        {
            Issuer = issuer,
            AccountName = accountName,
            Secret = encodedSecret,
            Uri = uri,
            QrCodeSvg = new SvgQRCode(data).GetGraphic(5),
            SetupToken = setupToken
        };
    }

    private byte[]? Read(string setupToken, string accountName)
    {
        if (string.IsNullOrWhiteSpace(setupToken) || string.IsNullOrWhiteSpace(accountName))
        {
            return null;
        }

        string payload;

        try
        {
            payload = _dataProtector.Unprotect(setupToken);
        }
        catch (CryptographicException)
        {
            // tampered with or expired
            return null;
        }

        var separator = payload.LastIndexOf('\n');

        return separator > 0 && payload[..separator].Equals(accountName, StringComparison.Ordinal)
            ? Convert.FromBase64String(payload[(separator + 1)..])
            : null;
    }
}
