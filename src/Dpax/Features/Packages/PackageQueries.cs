namespace Dpax.Features.Packages;

public sealed record PackageSearchQuery(
    string? Q = null,
    int Skip = 0,
    int Take = 20,
    bool Prerelease = false,
    string? SemVerLevel = null,
    string? PackageType = null
);

public sealed record PackageAutocompleteQuery(
    string? Q,
    string? Id,
    int Skip,
    int Take,
    bool Prerelease,
    string? SemVerLevel,
    string? PackageType
);

public sealed record PackageSearchPage(
    int TotalHits,
    IReadOnlyList<PackageSearchMatch> Data
);

public sealed record PackageSearchMatch(
    string Id,
    string NormalizedId,
    long TotalDownloads,
    IReadOnlyList<PackageSearchVersion> Versions
);

public sealed record PackageSearchVersion(
    string Version,
    string NormalizedVersion,
    long Downloads,
    string Description,
    string? Title,
    string? ProjectUrl,
    string Authors,
    string? Tags,
    IReadOnlyList<string> PackageTypes
);

public sealed record PackageAutocompleteResult(
    IReadOnlyList<string> Data,
    int? TotalHits = null
);

public sealed record PackageVersionMetadata(
    string Id,
    string NormalizedId,
    string Version,
    string NormalizedVersion,
    string Authors,
    string Description,
    string? Title,
    string? Tags,
    string? ProjectUrl,
    bool IsListed,
    DateTimeOffset PublishedAtUtc
);
