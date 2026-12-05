namespace Dpax.Dtos;

public sealed record SearchResultDto
{
    public required string Id { get; init; }

    public required string Version { get; init; }

    public string? Description { get; init; }

    public string? Title { get; init; }

    public string? Registration { get; init; }

    public string? ProjectUrl { get; init; }

    public string? IconUrl { get; init; }

    public string? LicenseUrl { get; init; }

    public IReadOnlyList<string> Authors { get; init; } = [];

    public IReadOnlyList<string> Owners { get; init; } = [];

    public IReadOnlyList<string> Tags { get; init; } = [];

    public IReadOnlyList<PackageVulnerabilityDto> Vulnerabilities { get; init; } = [];

    public long TotalDownloads { get; init; }

    public bool Verified { get; init; }

    public IReadOnlyList<SearchVersionDto> Versions { get; init; } = [];

    public IReadOnlyList<PackageTypeDto> PackageTypes { get; init; } = [];
}
