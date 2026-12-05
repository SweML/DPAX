using System.Text.Json.Serialization;

namespace Dpax.Dtos;

public sealed record CatalogIndexDto(
    Guid CommitId,
    DateTimeOffset CommitTimeStamp,
    int Count,
    IReadOnlyList<CatalogPageSummaryDto> Items
);

public sealed record CatalogPageSummaryDto(
    [property: JsonPropertyName("@id")] string Url,
    Guid CommitId,
    DateTimeOffset CommitTimeStamp,
    int Count
);

public sealed record CatalogPageDto(
    Guid CommitId,
    DateTimeOffset CommitTimeStamp,
    int Count,
    string Parent,
    IReadOnlyList<CatalogItemDto> Items
);

public sealed record CatalogItemDto(
    [property: JsonPropertyName("@id")] string Url,
    [property: JsonPropertyName("@type")] string Type,
    Guid CommitId,
    DateTimeOffset CommitTimeStamp,
    [property: JsonPropertyName("nuget:id")] string Id,
    [property: JsonPropertyName("nuget:version")] string Version
);

public sealed record CatalogPackageDetailsDto(
    [property: JsonPropertyName("@id")] string Url,
    [property: JsonPropertyName("@type")] string Type,
    [property: JsonPropertyName("catalog:commitId")] Guid CommitId,
    [property: JsonPropertyName("catalog:commitTimeStamp")] DateTimeOffset CommitTimeStamp,
    string Id,
    string Version,
    DateTimeOffset Created,
    DateTimeOffset Published,
    bool Listed,
    string PackageHash,
    string PackageHashAlgorithm,
    long PackageSize,
    string Authors,
    string Description,
    string? Title,
    string? ProjectUrl,
    IReadOnlyList<RegistrationDependencyGroupDto> DependencyGroups
);
