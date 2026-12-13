namespace Dpax.Configuration;

public sealed class PackageOptions
{
    public const string SectionName = "Packages";
    public const long MultipartOverheadBytes = 64 * 1024;

    public long MaxPackageBytes { get; set; } = 100 * 1024 * 1024;
    public long MaxManifestBytes { get; set; } = 1024 * 1024;
    public int MaxBoundaryLength { get; set; } = 128;

    public long MaxRequestBytes =>
        MaxPackageBytes + MultipartOverheadBytes;
}
