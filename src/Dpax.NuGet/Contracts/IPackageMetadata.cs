namespace Dpax.NuGet.Contracts;

public interface IPackageMetadata
{
    Task<IReadOnlyList<PackageVersionMetadata>> GetVersionsAsync(
        string id,
        CancellationToken ct
    );

    Task<PackageVersionMetadata?> GetVersionAsync(
        PackageIdentity identity,
        CancellationToken ct
    );
}
