using Dpax.NuGet.Contracts;

namespace Dpax.Features.Packages;

public sealed record PackageMetadata(
    PackageIdentity Identity,
    string Version,
    string Authors,
    string Description,
    string? Title,
    string? Tags,
    string? ProjectUrl,
    string[] PackageTypes
);
