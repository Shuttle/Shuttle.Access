using Microsoft.IdentityModel.Tokens;

namespace Shuttle.Access.WebApi;

/// <summary>
///     When each signing and encryption certificate starts being used (<see cref="CertificateOptions.ActivateAt" />).
/// </summary>
public interface ICertificateActivationSchedule
{
    void Add(string thumbprint, DateTimeOffset activateAt);
    bool IsActive(SecurityKey key);
}
