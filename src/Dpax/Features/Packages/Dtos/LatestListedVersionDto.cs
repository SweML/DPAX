namespace Dpax.Features.Packages.Dtos;

public sealed record LatestListedVersionDto(
    string Version,
    string Authors,
    string? Title,
    DateTimeOffset PublishedAtUtc
);
