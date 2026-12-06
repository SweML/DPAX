namespace Dpax.Services.Package;

public sealed record PackageMetadata(
    PackageIdentity Identity,
    string Version,
    string Authors,
    string Description,
    string? Title,
    string? Tags,
    string? ProjectUrl,
    string[] PackageTypes,
    bool RequiresSemVer2,
    PackageAssetLinks Assets
);
