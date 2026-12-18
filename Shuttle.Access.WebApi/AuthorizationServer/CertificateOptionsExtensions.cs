using System.Security.Cryptography.X509Certificates;

namespace Shuttle.Access.WebApi;

public static class CertificateOptionsExtensions
{
    extension(CertificateOptions certificateOptions)
    {
        public X509Certificate2 Load()
        {
            ArgumentNullException.ThrowIfNull(certificateOptions);

            if (!string.IsNullOrWhiteSpace(certificateOptions.Path))
            {
                return X509CertificateLoader.LoadPkcs12FromFile(certificateOptions.Path, string.IsNullOrEmpty(certificateOptions.Password) ? null : certificateOptions.Password, X509KeyStorageFlags.EphemeralKeySet);
            }

            using var store = new X509Store(certificateOptions.StoreName, certificateOptions.StoreLocation);

            store.Open(OpenFlags.ReadOnly);

            var certificates = store.Certificates.Find(X509FindType.FindByThumbprint, certificateOptions.Thumbprint, false);

            return certificates.Count == 1
                ? certificates[0]
                : throw new InvalidOperationException($"Could not find the certificate with thumbprint '{certificateOptions.Thumbprint}' in store '{certificateOptions.StoreLocation}/{certificateOptions.StoreName}'.");
        }
    }
}
