namespace Dpax.NuGet.Contracts;

public interface IPackageContent
{
    Task<IReadOnlyList<string>?> GetVersionsAsync(
        string id,
        CancellationToken ct
    );

    Task<byte[]?> GetManifestAsync(
        PackageIdentity identity,
        CancellationToken ct
    );

    // The caller owns the returned stream.
    Task<Stream?> OpenPackageAsync(
        PackageIdentity identity,
        bool countDownload,
        CancellationToken ct
    );
}
