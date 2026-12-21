namespace Dpax.Dtos.PackageRegistry;

public sealed record PackageDetailsDto(
    Guid Id,
    string Name,
    LatestListedVersionDetailsDto? Version
);
