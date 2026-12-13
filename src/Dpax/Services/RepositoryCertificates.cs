using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Dpax.Services;

internal sealed class RepositoryCertificates(
    IConfiguration configuration,
    IHostEnvironment environment
)
{
    public IReadOnlyDictionary<string, Certificate> Entries { get; } =
        Load(
            configuration.GetSection("RepositorySignatures:CertificateFiles").Get<string[]>() ?? [],
            environment.ContentRootPath
        );

    private static IReadOnlyDictionary<string, Certificate> Load(string[] paths, string contentRoot)
    {
        var certificates = new SortedDictionary<string, Certificate>(
            StringComparer.OrdinalIgnoreCase
        );
        foreach (string path in paths)
        {
            using var certificate = X509CertificateLoader.LoadCertificateFromFile(
                Path.GetFullPath(path, contentRoot)
            );
            string fingerprint = Convert.ToHexStringLower(
                certificate.GetCertHash(HashAlgorithmName.SHA256)
            );
            certificates.TryAdd(
                fingerprint,
                new Certificate(
                    certificate.RawData,
                    certificate.Subject,
                    certificate.Issuer,
                    certificate.NotBefore.ToUniversalTime(),
                    certificate.NotAfter.ToUniversalTime()
                )
            );
        }

        return certificates;
    }

    internal sealed record Certificate(
        byte[] Der,
        string Subject,
        string Issuer,
        DateTime NotBefore,
        DateTime NotAfter
    );
}
