using System.Collections.Concurrent;
using Microsoft.IdentityModel.Tokens;

namespace Shuttle.Access.WebApi;

public class CertificateActivationSchedule(TimeProvider timeProvider) : ICertificateActivationSchedule
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _activations = new(StringComparer.OrdinalIgnoreCase);

    public void Add(string thumbprint, DateTimeOffset activateAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(thumbprint);

        _activations[thumbprint] = activateAt;
    }

    public bool IsActive(SecurityKey key)
    {
        ArgumentNullException.ThrowIfNull(key);

        var thumbprint = key switch
        {
            X509SecurityKey x509SecurityKey => x509SecurityKey.Certificate.Thumbprint,
            _ => null
        };

        return thumbprint == null || !_activations.TryGetValue(thumbprint, out var activateAt) || activateAt <= timeProvider.GetUtcNow();
    }
}
