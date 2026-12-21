namespace Dpax.Dtos.PackageRegistry;

public sealed record LatestListedVersionDto(
    string Version,
    string Authors,
    string? Title,
    DateTimeOffset PublishedAtUtc
);
