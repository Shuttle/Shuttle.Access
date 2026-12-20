using System.Security.Cryptography.X509Certificates;
using Azure.Core;
using Azure.Security.KeyVault.Certificates;

namespace Shuttle.Access.WebApi;

public static class CertificateOptionsExtensions
{
    extension(CertificateOptions certificateOptions)
    {
        public bool IsKeyVaultCertificate => !string.IsNullOrWhiteSpace(certificateOptions.KeyVaultUri) || !string.IsNullOrWhiteSpace(certificateOptions.CertificateName);

        /// <summary>
        ///     The number of sources configured, which has to be exactly one.
        /// </summary>
        public int SourceCount =>
            (certificateOptions.IsKeyVaultCertificate ? 1 : 0) +
            (string.IsNullOrWhiteSpace(certificateOptions.Path) ? 0 : 1) +
            (string.IsNullOrWhiteSpace(certificateOptions.Thumbprint) ? 0 : 1);

        public X509Certificate2 Load(Func<TokenCredential> credential)
        {
            ArgumentNullException.ThrowIfNull(certificateOptions);
            ArgumentNullException.ThrowIfNull(credential);

            if (certificateOptions.IsKeyVaultCertificate)
            {
                // downloads the certificate with its private key (the secret behind the certificate)
                return new CertificateClient(new(certificateOptions.KeyVaultUri), credential())
                    .DownloadCertificate(new DownloadCertificateOptions(certificateOptions.CertificateName)
                    {
                        Version = string.IsNullOrWhiteSpace(certificateOptions.Version) ? null : certificateOptions.Version,
                        KeyStorageFlags = X509KeyStorageFlags.EphemeralKeySet
                    })
                    .Value;
            }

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
