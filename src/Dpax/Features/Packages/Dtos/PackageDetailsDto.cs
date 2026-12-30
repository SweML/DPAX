namespace Dpax.Features.Packages.Dtos;

public sealed record PackageDetailsDto(
    Guid Id,
    string Name,
    LatestListedVersionDetailsDto? Version
);
